// Adapted from Lingyu v1.2.3 (0e61ce1), MIT. See licenses/Lingyu-MIT.txt and licenses/Opensky-MIT.txt.
// Windows x64 only. Submit each complete gesture as one SendInput batch.
const ffi = require("@koromix/koffi-win32-x64");
const mac = false;
const keys = {
  enter: [36, 13],
  tab: [48, 9],
  space: [49, 32],
  escape: [53, 27],
  backspace: [51, 8],
  delete: [117, 46],
  left: [123, 37],
  right: [124, 39],
  down: [125, 40],
  up: [126, 38],
  home: [115, 36],
  end: [119, 35],
  pageup: [116, 33],
  pagedown: [121, 34],
  primary: [55, 17],
  ctrl: [59, 17],
  shift: [56, 16],
  alt: [58, 18],
  meta: [55, 91],
  "-": [27, 189],
  "=": [24, 187],
  ",": [43, 188],
  ".": [47, 190],
  "/": [44, 191],
  "[": [33, 219],
  "]": [30, 221],
  f1:[122,112], f2:[120,113], f3:[99,114], f4:[118,115], f5:[96,116], f6:[97,117], f7:[98,118], f8:[100,119], f9:[101,120], f10:[109,121], f11:[103,122], f12:[111,123],
};
[
  0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32,
  9, 13, 7, 16, 6,
].forEach((code, i) => (keys[String.fromCharCode(97 + i)] = [code, 65 + i]));
[29, 18, 19, 20, 21, 23, 22, 26, 28, 25].forEach(
  (code, i) => (keys[i] = [code, 48 + i]),
);
function windows() {
  const lib = ffi.load("user32.dll");
  const send = lib.func("uint32_t SendInput(uint32_t, const void *, int)");
  const mapVk = lib.func("uint32_t MapVirtualKeyW(uint32_t, uint32_t)");
  const held = lib.func("int16_t GetAsyncKeyState(int)");
  const metric = lib.func("int GetSystemMetrics(int)");
  const gdi = ffi.load("gdi32.dll");
  const getDC = lib.func("void *GetDC(void *)");
  const relDC = lib.func("int ReleaseDC(void *, void *)");
  const createCDC = gdi.func("void *CreateCompatibleDC(void *)");
  const delDC = gdi.func("int DeleteDC(void *)");
  const createCBmp = gdi.func("void *CreateCompatibleBitmap(void *, int, int)");
  const selObj = gdi.func("void *SelectObject(void *, void *)");
  const delObj = gdi.func("int DeleteObject(void *)");
  const setStretch = gdi.func("int SetStretchBltMode(void *, int)");
  const stretchBlt = gdi.func("int StretchBlt(void *, int, int, int, int, void *, int, int, int, int, uint32_t)");
  const getDIBits = gdi.func("int GetDIBits(void *, void *, uint32_t, uint32_t, _Out_ uint8_t *, const void *, uint32_t)");
  const batch = [];
  // Page Up through the arrows and Delete share scan codes with the keypad.
  // Without the extended flag, Num Lock makes Windows release Shift around them.
  const extended = new Set([33, 34, 35, 36, 37, 38, 39, 40, 46]);
  function key(code, down, unicode = false) {
    const b = Buffer.alloc(40);
    b.writeUInt32LE(1);
    if (unicode) {
      b.writeUInt16LE(code, 10);
    } else {
      b.writeUInt16LE(code, 8);
      b.writeUInt16LE(mapVk(code, 0) & 0xff, 10);
    }
    b.writeUInt32LE(
      (unicode ? 4 : extended.has(code) ? 1 : 0) | (down ? 0 : 2),
      12,
    );
    batch.push(b);
  }
  return {
    lib, held, metric,
    submit(check) {
      const packets = batch.splice(0);
      if(!packets.length) throw Error("空操作");
      check();
      if(send(packets.length,Buffer.concat(packets),40)!==packets.length) throw Error("Windows 未完整执行输入，请检查目标窗口。");
    },
    reset() { batch.length = 0; },
    capture(maxDim = 1280) {
      const sw = metric(0), sh = metric(1);
      if (!sw || !sh) throw Error("Opensky couldn’t see the screen.");
      let dw = sw, dh = sh;
      if (maxDim > 0 && Math.max(sw, sh) > maxDim) {
        if (sw >= sh) { dw = maxDim; dh = Math.max(1, Math.round((sh * maxDim) / sw)); }
        else { dh = maxDim; dw = Math.max(1, Math.round((sw * maxDim) / sh)); }
      }
      const sdc = getDC(null);
      if (!sdc) throw Error("Opensky couldn’t see the screen.");
      try {
        if (!this._gdi || this._gdi.dw !== dw || this._gdi.dh !== dh) {
          if (this._gdi) {
            try { selObj(this._gdi.mdc, this._gdi.old); delObj(this._gdi.bmp); delDC(this._gdi.mdc); } catch {}
          }
          const mdc = createCDC(sdc);
          const bmp = createCBmp(sdc, dw, dh);
          const old = selObj(mdc, bmp);
          const bi = Buffer.alloc(40);
          bi.writeUInt32LE(40, 0);
          bi.writeInt32LE(dw, 4);
          bi.writeInt32LE(-dh, 8);
          bi.writeUInt16LE(1, 12);
          bi.writeUInt16LE(32, 14);
          this._gdi = { dw, dh, mdc, bmp, old, bi, bitmap: Buffer.allocUnsafe(dw * dh * 4) };
        }
        const { mdc, bmp, bi, bitmap } = this._gdi;
        setStretch(mdc, maxDim >= 1920 || maxDim === 0 ? 4 : 3);
        if (!stretchBlt(mdc, 0, 0, dw, dh, sdc, 0, 0, sw, sh, 0x00CC0020))
          throw Error("Opensky couldn’t see the screen.");
        if (getDIBits(mdc, bmp, 0, dh, bitmap, bi, 0)!==dh)
          throw Error("Opensky couldn’t see the screen.");
        return { width: dw, height: dh, bitmap };
      } finally {
        relDC(null, sdc);
      }
    },
    async click(p, button, count = 1) {
      const flag = button === "right" ? 8 : 2;
      const [left, top, width, height] = [76, 77, 78, 79].map((i) => metric(i));
      const ax = Math.round(((p.x - left) * 65535) / Math.max(1, width - 1));
      const ay = Math.round(((p.y - top) * 65535) / Math.max(1, height - 1));
      const emitMouse = (f, abs = false) => {
        const b = Buffer.alloc(40);
        if (abs) { b.writeInt32LE(ax, 8); b.writeInt32LE(ay, 12); }
        b.writeUInt32LE(f, 20);
        batch.push(b);
      };
      emitMouse(0xc001, true);
      for(let i=0;i<count;i++) { emitMouse(flag); emitMouse(flag*2); }
    },
    scroll(dy) {const b=Buffer.alloc(40);b.writeInt32LE(-dy,16);b.writeUInt32LE(2048,20);batch.push(b);},
    key: (code, down) => key(code, down),
    type(value) {
      for (let i = 0; i < value.length; i++)
        for (const down of [true, false]) key(value.charCodeAt(i), down, true);
    },
  };
}
const driver = windows();
driver.press = async (value) => {
  const chord = value.split("+");
  const modifiers = {
    primary: 1 << 20,
    meta: 1 << 20,
    shift: 1 << 17,
    ctrl: 1 << 18,
    alt: 1 << 19,
  };
  if (
    chord.length > 5 ||
    chord.some(
      (k, i) =>
        !Object.hasOwn(keys, k) ||
        (i < chord.length - 1 && !Object.hasOwn(modifiers, k)),
    )
  )
    throw Error("Unsupported shortcut");
  let mask = 0;
  const held = [];
  try {
    for (const k of chord) {
      mask |= modifiers[k] || 0;
      driver.key(keys[k][mac ? 0 : 1], true, mask);
      held.unshift(k);
    }
  } finally {
    for (const k of held) {
      mask &= ~(modifiers[k] || 0);
      driver.key(keys[k][mac ? 0 : 1], false, mask);
    }
  }
};
module.exports = driver;
