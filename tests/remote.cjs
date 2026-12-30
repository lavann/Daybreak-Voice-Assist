// Optional UI tests: npm install --no-save playwright, then npx playwright install chromium.
const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict');
const {chromium}=require('playwright');
const source=fs.readFileSync(path.join(__dirname,'../panel/Voice-Remote.html'),'utf8');
async function exercise(){
 const browser=await chromium.launch({headless:true,executablePath:process.env.TEST_CHROMIUM||undefined});
 try{
  for(const width of [320,390,768]){
   const page=await browser.newPage({viewport:{width,height:900},hasTouch:true});
   const requests=[];
   page.setDefaultTimeout(4500);
   await page.route('**/*',route=>{
    if(route.request().url()==='https://fixture.invalid/')return route.fulfill({contentType:'text/html',body:'<html><body></body></html>'});
    requests.push(route.request().url());return route.abort()
   });
   await page.goto('https://fixture.invalid/');
   await page.setContent(source);
   await page.getByRole('button',{name:'Open browser',exact:true}).click();
   assert.equal(await page.locator('#command').inputValue(),'Open browser');
   assert(await page.locator('#run').isDisabled());
   assert(await page.locator('#pause').isDisabled());
   assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
   await page.setContent('<iframe style="position:fixed;inset:0;width:100%;height:100%;border:0" sandbox="allow-scripts"></iframe>');
   await page.evaluate(html=>{
    window.calls=[];
    const frame=document.querySelector('iframe');
    window.addEventListener('message',e=>{
     if(e.source!==frame.contentWindow)return;
     const v=e.data;
     if(!v.id)return;
     window.calls.push(v);
     const result=v.method==='ui/initialize'?{protocolVersion:'2026-01-26'}:
      {content:[{type:'text',text:v.params.name==='daybreak_pause'?'Daybreak control paused.':'<img onerror="alert(1)"> received'}]};
     e.source.postMessage({jsonrpc:'2.0',id:v.id,result},'*');
    });
    frame.srcdoc=html;
   },source.replace('const embedded=false;','const embedded=true;'));
   const panel=page.frameLocator('iframe');
   await panel.getByText('Host linked').waitFor({timeout:5000});
   await panel.getByText('Windows',{exact:true}).tap();
   await panel.getByRole('button',{name:'Snap left',exact:true}).tap();
   assert.equal(await page.evaluate(()=>window.calls.length),1);
   await panel.getByText('Send to PC').tap();
   await panel.getByText(/received/).waitFor();
   assert.equal(await panel.locator('img').count(),0);
   let req=await page.evaluate(()=>window.calls.at(-1));
   assert.deepEqual(req.params,{name:'daybreak_command',arguments:{command:'Snap left'}});
   await panel.getByRole('button',{name:'Pause all'}).tap();
   await panel.getByText('Paused',{exact:true}).waitFor();
   assert.equal(await page.evaluate(()=>window.calls.at(-1).params.name),'daybreak_pause');
   assert.deepEqual(requests,[]);
   await panel.getByText('Agents',{exact:true}).tap();
   await panel.getByRole('button',{name:'Read Studio',exact:true}).tap();
   assert.equal(await panel.locator('#command').inputValue(),'Read Studio');
   assert.equal(await page.evaluate(()=>window.calls.length),3);
   assert(await panel.locator('body').evaluate(b=>b.scrollWidth<=innerWidth));
   if(process.env.PANEL_CAPTURE)await page.screenshot({path:path.join(process.env.PANEL_CAPTURE,'mobile-'+width+'.png')});
   await page.close();
   console.log('PASS offline, paired simulator, review, pause, no network, width',width);
  }
 }finally{await browser.close()}
}
exercise().catch(e=>{console.error(e);process.exitCode=1});
