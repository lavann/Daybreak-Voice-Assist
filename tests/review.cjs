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
            if(action==='allow'){
              const sample=document.createElement('canvas');
              sample.width=80;sample.height=40;
              content.push({type:'image',mimeType:'image/jpeg',data:sample.toDataURL('image/jpeg').split(',')[1]});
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
          assert.equal(await app.locator('#view').evaluate(v=>v.naturalWidth),80);
        }else assert.equal(await app.locator('#view').isVisible(),false);
      }
      assert.deepEqual(network,[]);
      await p.close();
      console.log('PASS',width,colour,action);
    }
  } finally {await browser.close()}
})().catch(error=>{console.error(error);process.exitCode=1});
