"use strict";
const { desktop } = require("./service.cjs");
const assert = require("node:assert/strict");
const fs=require("node:fs"), path=require("node:path"), os=require("node:os");

// Simulate a patterned button, then move to a visually different page.
function fixture(file) {
  const width=1280, height=720;
  const bitmap=Buffer.alloc(width*height*4);
  for(let y=0;y<height;y++) for(let x=0;x<width;x++)
    bitmap.writeUInt32LE(((x>>3)^(y>>3))&1 ? 0xffffff : 0,4*(y*width+x));
  const driver={
    count:0,blocked:false,reset(){},capture:()=>({bitmap,width,height}),
    press(v){this.key=v;},type(v){this.text=v;},scroll(v){this.dy=v;},click(p){this.point=p;},
    submit(check){check();this.count++;}
  };
  const target=()=>({width,height,cursor:{x:640,y:360},check(){if(driver.blocked)throw Error("test blocked");}});
  return { ...desktop(driver,target,file),driver,bitmap };
}

async function test() {
  const file=path.join(os.tmpdir(),"tinglan-fixture-"+process.pid+".json");
  let app=fixture(file);
  const step={scope:"Test",gesture:"click",label:"选项",window:1,x:640,y:360};
  const call=(op,extra={})=>app.handle({...step,op,...extra});
  try {
    await assert.rejects(call("pointer"));
    await call("start");
    const samples=(await call("status")).samples;
    await call("view",{fresh:true});
    assert((await call("status")).samples>samples);
    assert.equal((await call("lookup")).hit,false);
    await assert.rejects(call("click",{version:9999}));
    assert.equal((await call("click")).learned,true);
    assert.equal((await call("lookup")).hit,true);
    assert.equal((await call("lookup",{scope:"Other"})).hit,false);
    assert.equal((await call("lookup",{gesture:"double_click"})).hit,false);
    app.stop();
    assert(!fs.readFileSync(file,"utf8").includes("pixels"));
    app=fixture(file);
    await call("start");
    const times=[];
    for(let i=0;i<80;i++) {
      const start=performance.now();
      const match=await call("lookup");
      assert(match.hit);
      await call("click",match);
      times.push(performance.now()-start);
    }
    times.sort((a,b)=>a-b);
    console.log("1280x720 fixture, cache + revalidation + mock click, ms p50="+times[40].toFixed(2)+" p95="+times[76].toFixed(2));
    app.bitmap.fill(100);
    assert.equal((await call("lookup")).hit,false);
    await assert.rejects(call("click",{hit:true}));
    await assert.rejects(call("teach"));
    const view=await call("view",{compare:true});
    assert(view.previous && !view.previous.equals(view.pixels));
    assert((await call("status")).changed);
    await call("quick",{label:"向下滚动"});assert.equal(app.driver.dy,500);
    await call("quick",{label:"全选"});assert.equal(app.driver.key,"primary+a");
    await call("type",{label:"你好"});assert.equal(app.driver.text,"你好");
    await assert.rejects(call("type",{label:"换\n行"}));
    app.driver.blocked=true;
    const before=app.driver.count;
    await assert.rejects(call("pointer"));
    assert.equal(app.driver.count,before);
    await call("clear");
    assert.equal((await call("status")).count,0);
    console.log("PASS desktop memory, stale target rejection, changes, shortcuts, typing and stop");
  } finally {
    app.stop();
    if(fs.existsSync(file))fs.unlinkSync(file);
  }
}
if(process.argv.includes("--test")) test().catch(e=>{ console.error(e);process.exitCode=1; });
else require("./service.cjs").serve(fixture(null));
