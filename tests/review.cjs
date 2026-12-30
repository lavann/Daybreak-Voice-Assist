// Offline MCP Apps host. No connection to a real account or Windows tools.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const source=fs.readFileSync(path.join(__dirname,'../src/Review.html'),'utf8');
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.TEST_CHROMIUM});
  try {
    for(const [width,colour,action] of [[320,'dark','deny'],[390,'light','expire'],[768,'dark','allow'],[1024,'light','allow']]){
      const p=await browser.newPage({viewport:{width,height:860},hasTouch:true,isMobile:true,colorScheme:colour});
      p.setDefaultTimeout(5000);
      const network=[];
      await p.route('**/*',r=>{
        if(r.request().url()==='https://fixture.invalid/')return r.fulfill({contentType:'text/html',body:'<meta name="viewport" content="width=device-width, initial-scale=1">'});
        network.push(r.request().url());return r.abort();
      });
      await p.goto('https://fixture.invalid/');
      await p.evaluate(({source,action})=>{
        const frame=document.createElement('iframe');
        frame.style='position:fixed;inset:0;width:100%;height:100%;border:0';
        frame.sandbox='allow-scripts';
        window.calls=[];
        window.addEventListener('message',e=>{
          if(e.source!==frame.contentWindow)return;
          const send=out=>frame.contentWindow.postMessage({jsonrpc:'2.0',...out},'*');
          const {method,id,params}=e.data;
          if(method==='ui/initialize')send({id,result:{protocolVersion:params.protocolVersion,hostContext:{}}});
          if(method==='ui/notifications/initialized'){
            const item={host:'Study',ticket:'b'.repeat(32),trial:action==='deny',review:'<img src=x onerror=bad()> '+ 'LongText'.repeat(23),expires:Date.now()+(action==='expire'?-1:90000)};
            send({method:'ui/notifications/tool-result',params:{_meta:{daybreakReview:item}}});
            send({method:'ui/notifications/tool-result',params:{_meta:{daybreakReview:{...item,ticket:'c'.repeat(32)}}}});
          }
          if(method==='tools/call'){
            window.calls.push(params);
            const content=[{type:'text',text:'Decision received'}];
            if(params.name!=='daybreak_review'){
              const {x,y,toX,toY}=params.arguments;
              const item={host:'Study',ticket:'d'.repeat(32),review:'Confirm selected target',expires:Date.now()+40000,
                preview:{image:window.fixture,width:1200,height:600,x,y,toX,toY}};
              send({id,result:{_meta:{daybreakReview:item}}});
              return;
            }
            if(action==='allow'&&params.arguments.ticket.startsWith('b')){
              const sample=document.createElement('canvas');
              sample.width=1200;sample.height=600;
              window.fixture=sample.toDataURL('image/jpeg').split(',')[1];
              content[0].text=JSON.stringify({summary:'Decision received',snapshot:'a'.repeat(16),width:1200,height:600,keyboard:true,expires:Date.now()+60000});
              content.push({type:'image',mimeType:'image/jpeg',data:window.fixture});
            }
            send({id,result:{content}});
          }
        });
        frame.srcdoc=source;
        document.body.append(frame);
      },{source,action});
      const app=p.frameLocator('iframe');
      await app.getByText(/Study/).waitFor();
      assert.equal(await app.locator('#request img').count(),0);
      assert.equal(await app.locator('#view').isVisible(),false);
      assert.equal(await app.locator('body').evaluate(b=>b.scrollWidth<=innerWidth),true);
      await app.locator('#allow').evaluate(b=>b.click());
      assert.deepEqual(await p.evaluate(()=>window.calls),[]);
      if(action==='expire'){
        await app.getByText(/Expired/).waitFor();
        assert.equal(await app.locator('#allow').isVisible(),false);
      }else{
        const button=app.locator('#'+action);
        assert.ok((await button.boundingBox()).height>=44);
        await button.tap();
        await app.getByText('Decision received').waitFor();
        assert.deepEqual(await p.evaluate(()=>window.calls),[{name:'daybreak_review',arguments:{ticket:'b'.repeat(32),choice:action}}]);
        assert.equal(await button.isVisible(),false);
        if(action==='allow'){
          await app.locator('#view').waitFor();
          const pic=app.locator('#view'),drag=width===1024;
          assert.equal(await pic.evaluate(v=>v.naturalWidth),1200);
          assert.ok(await app.locator('#propose').isDisabled());
          if(drag)await app.locator('#action').selectOption('drag');
          const box=await pic.boundingBox();
          assert.ok(box.width<=620 && Math.abs(box.width/box.height-2)<0.01);
          await pic.tap({position:{x:box.width/4,y:box.height/2}});
          await app.locator('#start').waitFor();
          if(drag){
            assert.ok(await app.locator('#propose').isDisabled());
            await pic.tap({position:{x:box.width*3/4,y:box.height/4}});
            await app.locator('#end').waitFor();
          }
          await app.locator('#propose').evaluate(b=>b.click());
          assert.equal(await p.evaluate(()=>window.calls.length),1);
          await app.locator('#propose').tap();
          await app.getByText('Confirm selected target').waitFor();
          const proposal=await p.evaluate(()=>window.calls[1]);
          assert.equal(proposal.name,drag?'daybreak_drag':'daybreak_pointer');
          assert.ok(Math.abs(proposal.arguments.x-300)<4 && Math.abs(proposal.arguments.y-300)<4);
          if(drag)assert.ok(Math.abs(proposal.arguments.toX-900)<4 && Math.abs(proposal.arguments.toY-150)<4);
          await app.locator('#start').waitFor();
          assert.equal(await p.evaluate(()=>window.calls.length),2);
          await app.locator('#allow:enabled').waitFor();
          await app.locator(drag?'#deny':'#allow').tap();
          await app.getByText('Decision received').waitFor();
          assert.deepEqual(await p.evaluate(()=>window.calls.slice(2)),[{name:'daybreak_review',arguments:{ticket:'d'.repeat(32),choice:drag?'deny':'allow'}}]);
        }else assert.equal(await app.locator('#view').isVisible(),false);
      }
      assert.deepEqual(network,[]);
      await p.close();
      console.log('PASS',width,colour,action);
    }
  } finally {await browser.close()}
})().catch(error=>{console.error(error);process.exitCode=1});
