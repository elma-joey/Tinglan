// Adapted from Lingyu v1.2.3 (0e61ce1), MIT. See licenses/Lingyu-MIT.txt and licenses/Opensky-MIT.txt.
const { readFileSync, writeFileSync, mkdirSync } = require("node:fs");
const { dirname } = require("node:path");

const GRID = 16; // 16x16 = 256 grayscale samples
const HALF = 24; // 48x48 pixel window around target (at ~1280x720)
const MAX_COMMANDS = 200;
const MAX_VARIANTS = 3;
const MAX_MAE = 9;
const MIN_STD = 12;
const ALLOWED_ACTIONS = new Set(["click", "double_click", "right_click"]);
const AMBIGUOUS_RE =
  /^(?:这|那|这里|那里|这个|那个|它|上面|下面|左边|右边|继续|好|好的|可以|行|确定吧|再点一次|重试|here|there|this|that|it|yes|ok|管上|压死|能压就压|随便出|随便压|换一组|打左边|打右边|打中间|打上面|打下面|打这个|打那个|打小兵|买这个|买那个|选第一个|选第二个|选第三个|往左走|往右走|往前走|往后走|放技能|闪现|大招)$/i;
// Bind every label to a specific application, desktop size and click type.
function normalize(text) {
  if (typeof text !== "string") return "";
  const label = text.split("|").pop();
  return label.length >= 2 && label.length <= 24 && !AMBIGUOUS_RE.test(label) ? text : "";
}

function samplePatch(bitmap, width, height, nx, ny) {
  if (!bitmap || !width || !height) return null;
  if (!Number.isFinite(nx) || !Number.isFinite(ny)) return null;
  const cx = Math.round((nx * width) / 1000);
  const cy = Math.round((ny * height) / 1000);
  const x0 = Math.max(0, Math.min(width - HALF * 2, cx - HALF));
  const y0 = Math.max(0, Math.min(height - HALF * 2, cy - HALF));
  if (x0 < 0 || y0 < 0 || x0 + HALF * 2 > width || y0 + HALF * 2 > height)
    return null;

  const out = new Uint8Array(GRID * GRID);
  const step = (HALF * 2) / GRID;
  let sum = 0;
  let sumSq = 0;
  let k = 0;
  for (let gy = 0; gy < GRID; gy++) {
    const py = y0 + Math.floor((gy + 0.5) * step);
    const row = py * width * 4;
    for (let gx = 0; gx < GRID; gx++) {
      const px = x0 + Math.floor((gx + 0.5) * step);
      const off = row + px * 4;
      // Electron/Windows bitmap is BGRA
      const luma =
        (bitmap[off] * 29 + bitmap[off + 1] * 150 + bitmap[off + 2] * 77) >> 8;
      out[k++] = luma;
      sum += luma;
      sumSq += luma * luma;
    }
  }
  const mean = sum / out.length;
  const variance = sumSq / out.length - mean * mean;
  if (variance < MIN_STD * MIN_STD) return null;
  return out;
}

function comparePatch(a, b) {
  if (!a || !b || a.length !== b.length) return { ok: false, mae: 255 };
  let diff = 0;
  let close = 0;
  for (let i = 0; i < a.length; i++) {
    const d = Math.abs(a[i] - b[i]);
    diff += d;
    if (d <= 18) close++;
  }
  const mae = diff / a.length;
  return { ok: mae <= MAX_MAE && close >= a.length * 0.85, mae };
}

class ActionCache {
  constructor(filePath) {
    this.filePath = filePath;
    this.frames = []; // latest reference { url, bitmap, width, height }
    this.entries = new Map(); // key -> [{ action, x, y, patchB64, patchBuf, ts }]
    this._saveTimer = null;
    this._load();
  }
  _load() {
    if (!this.filePath) return;
    try {
      const raw = JSON.parse(readFileSync(this.filePath, "utf8"));
      if (!raw || typeof raw !== "object") return;
      for (const [k, list] of Object.entries(raw)) {
        if (!Array.isArray(list)) continue;
        const valid = [];
        for (const v of list) {
          if (
            v &&
            ALLOWED_ACTIONS.has(v.action) &&
            Number.isFinite(v.x) &&
            Number.isFinite(v.y) && v.x >= 0 && v.y >= 0 && v.x < 1000 && v.y < 1000 &&
            typeof v.patch === "string"
          ) {
            const buf = Buffer.from(v.patch, "base64");
            if (buf.length === GRID * GRID) {
              valid.push({
                action: v.action,
                x: v.x,
                y: v.y,
                patch: v.patch,
                buf,
                ts: v.ts || Date.now(),
              });
            }
          }
        }
        if (valid.length) this.entries.set(k, valid.slice(0, MAX_VARIANTS));
      }
    } catch {}
  }
  _scheduleSave() {
    if (!this.filePath) return;
    clearTimeout(this._saveTimer);
    this._saveTimer = setTimeout(() => this.flush(), 250);
  }
  setFrame(url, bitmap, width, height) {
    if (!url || !bitmap) return;
    const copy = bitmap; // reference only while evaluating an action
    this.frames.push({ url, bitmap: copy, width, height });
    if (this.frames.length > 1) this.frames.shift();
  }
  _getFrame(url) {
    for (let i = this.frames.length - 1; i >= 0; i--) {
      if (this.frames[i].url === url) return this.frames[i];
    }
    return null;
  }
  match(text, url) {
    const key = normalize(text);
    if (!key) return null;
    const list = this.entries.get(key);
    if (!list || !list.length) return null;
    const frame = this._getFrame(url);
    if (!frame) return null;
    let best = null;
    let bestMae = Infinity;
    for (const item of list) {
      const cur = samplePatch(
        frame.bitmap,
        frame.width,
        frame.height,
        item.x,
        item.y,
      );
      const cmp = comparePatch(cur, item.buf);
      if (cmp.ok && cmp.mae < bestMae) {
        bestMae = cmp.mae;
        best = item;
      }
    }
    if (!best) return null;
    best.ts = Date.now();
    // Refresh LRU order
    this.entries.delete(key);
    this.entries.set(key, list);
    return { action: best.action, x: best.x, y: best.y };
  }
  remember(text, step, url) {
    if (!step || !ALLOWED_ACTIONS.has(step.action)) return false;
    const key = normalize(text);
    if (!key) return false;
    const frame = this._getFrame(url);
    if (!frame) return false;
    const patch = samplePatch(
      frame.bitmap,
      frame.width,
      frame.height,
      step.x,
      step.y,
    );
    if (!patch) return false;
    const buf = Buffer.from(patch);
    const b64 = buf.toString("base64");
    const list = (this.entries.get(key) || []).filter(
      (v) => Math.hypot(v.x - step.x, v.y - step.y) > 25,
    );
    list.unshift({
      action: step.action,
      x: Math.round(step.x),
      y: Math.round(step.y),
      patch: b64,
      buf,
      ts: Date.now(),
    });
    if (list.length > MAX_VARIANTS) list.length = MAX_VARIANTS;
    this.entries.delete(key);
    this.entries.set(key, list);
    while (this.entries.size > MAX_COMMANDS) {
      const oldest = this.entries.keys().next().value;
      this.entries.delete(oldest);
    }
    this._scheduleSave();
    return true;
  }
  flush(reportError = false) {
    if (!this._saveTimer || !this.filePath) return;
    clearTimeout(this._saveTimer);
    this._saveTimer = null;
    try {
      mkdirSync(dirname(this.filePath), { recursive: true });
      const obj = {};
      for (const [k, list] of this.entries) {
        obj[k] = list.map(({ action, x, y, patch, ts }) => ({
          action, x, y, patch, ts,
        }));
      }
      writeFileSync(this.filePath, JSON.stringify(obj));
    } catch (error) {
      if (reportError) throw Error("无法更新本机记忆文件，请检查文件权限。");
    }
  }
  stats() {
    let variants = 0;
    const items = [];
    for (const [key, list] of this.entries) {
      variants += list.length;
      items.push({ command: key, action: list[0]?.action || "click", count: list.length });
    }
    return { commands: this.entries.size, variants, items: items.reverse().slice(0, 12) };
  }
  clear() {
    this.entries.clear();
    this._scheduleSave();
    this.flush(true);
  }
}

module.exports = { ActionCache, normalize, samplePatch, comparePatch };
