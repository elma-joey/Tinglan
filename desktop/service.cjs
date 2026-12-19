"use strict";
const { ActionCache } = require("./action-cache.cjs");
const quick = require("./quick.cjs");
const { join } = require("node:path");
const { createInterface } = require("node:readline");

// Only local samples. Never stream the desktop to a provider or store it on disk.
function changed(a, b) {
  if (!a || a.width !== b.width || a.height !== b.height) return true;
  let count = 0;
  for (let y = 4; y < a.height; y += 8)
    for (let i = 4 * (y * a.width + 4); i < 4 * (y + 1) * a.width; i += 32)
      if ((Math.abs(a.bitmap[i + 1] - b.bitmap[i + 1]) > 32 ||
           Math.abs(a.bitmap[i] - b.bitmap[i]) > 48 ||
           Math.abs(a.bitmap[i+2] - b.bitmap[i+2]) > 48) && ++count >= 40) return true;
  return false;
}

function desktop(driver, target, file) {
  const memory = new ActionCache(file);
  let current, previous, lastChange = -Infinity, samples = 0, timer;
  const sample = () => {
    const raw = driver.capture(1280);
    const at = performance.now();
    // The GDI bitmap is reused. Preserve only the most recent distinct views.
    if (changed(current, raw)) {
      previous = current && current.width === raw.width && current.height === raw.height ? current : null;
      if (previous) lastChange = at;
      current = { ...raw, bitmap: Buffer.from(raw.bitmap), at, version: samples + 1 };
    } else {
      raw.bitmap.copy(current.bitmap);
      current.at = at;
    }
    if (previous && at - previous.at > 8000) previous = null;
    samples++;
    return current;
  };
  function stop() {
    clearInterval(timer);
    timer = current = previous = null;
    lastChange = -Infinity;
    memory.frames = [];
    memory.flush();
  }
  async function handle(m) {
    if (m.op === "clear") { memory.clear(); return {}; }
    if (m.op === "start") {
      stop();
      sample();
      timer = setInterval(() => {
        try { sample(); } catch { stop(); }
      }, 180);
      return {};
    }
    if (!timer) throw Error("屏幕采集已中断，请重新打开实时感知。");
    if (m.op === "status") return {
      samples, version: current.version, changed: performance.now() - lastChange < 1800,
      count: memory.entries.size, age: Math.round(performance.now() - current.at),
    };
    if (m.op === "view") {
      const frame = !m.fresh && performance.now() - current.at <= 150 ? current : sample();
      return { width: frame.width, height: frame.height, version: frame.version, pixels: frame.bitmap,
        previous: m.compare && previous ? previous.bitmap : null };
    }
    const { width, height, check, cursor } = target(m);
    check();
    driver.reset();
    if (m.op === "quick") {
      const step = quick(m.label);
      if (!step) throw Error("没有这个快捷操作。");
      if (step.action === "scroll") {
        check(cursor);
        driver.scroll(step.dy);
      } else await driver.press(step.text);
      driver.submit(() => check(step.action === "scroll" ? cursor : null));
      return {};
    }
    if (m.op === "type") {
      if (!m.label || m.label.length > 300 || /[\x00-\x1f\x7f]/.test(m.label))
        throw Error("只支持最多 300 字的单行文本。");
      driver.type(m.label);
      driver.submit(check);
      return {};
    }
    const action = m.gesture;
    if (!["click","double_click","right_click"].includes(action)) throw Error("不支持的鼠标操作。");
    if (m.op === "pointer") {
      check(cursor);
      await driver.click(cursor, action === "right_click" ? "right" : "left", action === "double_click" ? 2 : 1);
      driver.submit(() => check(cursor));
      return {};
    }
    if (!m.scope || !m.label || m.label.includes("|")) throw Error("缺少应用或按钮名称。");
    const key = [m.scope, width, height, action, m.label].join("|");
    const frame = sample();
    memory.setFrame("now", frame.bitmap, frame.width, frame.height);
    const pixels = item => ({ x: Math.round(item.x * width / 1000), y: Math.round(item.y * height / 1000) });
    const normalized = p => ({ action, x: Math.round(p.x * 1000 / width), y: Math.round(p.y * 1000 / height) });
    if (m.op === "lookup") {
      const hit = memory.match(key, "now");
      if (!hit || hit.action !== action) return { hit: false, version: frame.version, width, height };
      const p = pixels(hit);
      check(p);
      return { hit: true, ...p };
    }
    if (m.op === "teach") {
      check(cursor);
      if (!memory.remember(key, normalized(cursor), "now")) throw Error("此处特征不够明显，或名称太短。请对准按钮文字再试。");
      return {};
    }
    if (m.op !== "click") throw Error("未知操作。");
    if (m.version && m.version !== frame.version) throw Error("画面已变化，取消文字定位。");
    const p = {x: m.x, y: m.y};
    if (m.hit) {
      const hit = memory.match(key, "now");
      if (!hit || hit.action !== action || pixels(hit).x !== p.x || pixels(hit).y !== p.y)
        throw Error("按钮已变化，取消了点击。");
    }
    check(p);
    await driver.click(p, action === "right_click" ? "right" : "left", action === "double_click" ? 2 : 1);
    driver.submit(() => check(p));
    return { learned: !m.hit && memory.remember(key, normalized(p), "now") };
  }
  return { handle, stop };
}

function windowsTarget(driver) {
  const {lib, metric, held} = driver;
  lib.func("int SetProcessDPIAware()")();
  const front = lib.func("uintptr_t GetForegroundWindow()");
  const at = lib.func("uintptr_t WindowFromPoint(int64_t)");
  const root = lib.func("uintptr_t GetAncestor(uintptr_t, uint32_t)");
  const pointer = lib.func("int GetCursorPos(_Out_ int32_t *)");
  return m => {
    const width = metric(0), height = metric(1);
    function check(p) {
      if (!m.window || front() !== m.window || metric(0) !== width || metric(1) !== height)
        throw Error("前台窗口或屏幕已变化，操作已取消。");
      if ([1,2,4,16,17,18,27,91,92].some(k => held(k) < 0)) throw Error("检测到手动操作，已暂停。");
      if (p && (!Number.isInteger(p.x) || !Number.isInteger(p.y) ||
          p.x < 0 || p.x >= width || p.y < 0 || p.y >= height ||
          root(at(p.y * 4294967296 + p.x), 2) !== m.window))
        throw Error("目标不在主屏前台窗口内，已取消。");
    }
    const pos = new Int32Array(2);
    if (!pointer(pos)) throw Error("鼠标位置不可用。");
    return {width,height,check,cursor:{x:pos[0],y:pos[1]}};
  };
}

// Small length-prefixed JSON header, followed by zero to two BGRA buffers.
// Do not stringify millions of pixels on every OCR update.
function serve(live) {
  const input = createInterface({ input: process.stdin });
  input.on("close", () => live.stop());
  process.stdout.on("error",()=>input.close());
  const emit = ({pixels,previous,...fields}) => {
    const header=Buffer.from(JSON.stringify({...fields,frame:!!pixels,hasPrevious:!!previous}));
    const size=Buffer.alloc(4);
    size.writeInt32LE(header.length);
    process.stdout.write(size);
    process.stdout.write(header);
    if(pixels) process.stdout.write(Buffer.from(pixels));
    if(previous) process.stdout.write(Buffer.from(previous));
  };
  input.on("line", line => {
    Promise.resolve().then(() => live.handle(JSON.parse(line))).then(emit, e => emit({error:e.message}));
  });
}
module.exports = { desktop, changed, windowsTarget, serve };
if (require.main === module) {
  const driver = require("./native.cjs");
  serve(desktop(driver, windowsTarget(driver), join(process.env.LOCALAPPDATA,"Tinglan","actions.json")));
}
