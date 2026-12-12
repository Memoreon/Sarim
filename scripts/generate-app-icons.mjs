// Renders the FocusGuard mark for the desktop app: a multi-size .ico for the exe/window and
// tray PNGs in pine (ready) and ember (a strict lock is enforcing).
// Usage: node scripts/generate-app-icons.mjs   (no dependencies; 4x4 supersampled anti-aliasing)
import { writeFileSync, mkdirSync } from 'node:fs';
import { deflateSync } from 'node:zlib';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const outDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'src', 'FocusGuard.UI', 'Assets');
const EMERALD = [0x18, 0x83, 0x54]; // Sarim brand primary (#188354)
const CRIMSON = [0xd9, 0x2d, 0x20]; // strict-lock crimson (#D92D20)
const WHITE = [0xff, 0xff, 0xff];

const shader = (disc) => (x, y) => {
  const dx = x - 0.5, dy = y - 0.5;
  if (dx * dx + dy * dy > 0.5 * 0.5) return null;
  if (Math.abs(dy) < 0.09 && Math.abs(dx) < 0.29) return WHITE;
  return disc;
};

function render(size, shade) {
  const ss = 4, raw = Buffer.alloc((size * 4 + 1) * size);
  for (let py = 0; py < size; py++) {
    raw[py * (size * 4 + 1)] = 0;
    for (let px = 0; px < size; px++) {
      let r = 0, g = 0, b = 0, a = 0;
      for (let sy = 0; sy < ss; sy++) for (let sx = 0; sx < ss; sx++) {
        const c = shade((px + (sx + 0.5) / ss) / size, (py + (sy + 0.5) / ss) / size);
        if (c) { r += c[0]; g += c[1]; b += c[2]; a++; }
      }
      const o = py * (size * 4 + 1) + 1 + px * 4;
      raw[o] = a ? r / a : 0; raw[o + 1] = a ? g / a : 0; raw[o + 2] = a ? b / a : 0;
      raw[o + 3] = Math.round((a / (ss * ss)) * 255);
    }
  }
  return png(size, raw);
}

function png(size, raw) {
  const crcTable = Array.from({ length: 256 }, (_, n) => {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    return c >>> 0;
  });
  const crc = (buf) => { let c = 0xffffffff; for (const byte of buf) c = crcTable[(c ^ byte) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
  const chunk = (type, data) => {
    const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
    const body = Buffer.concat([Buffer.from(type), data]);
    const sum = Buffer.alloc(4); sum.writeUInt32BE(crc(body));
    return Buffer.concat([len, body, sum]);
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0); ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8; ihdr[9] = 6;
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', ihdr), chunk('IDAT', deflateSync(raw)), chunk('IEND', Buffer.alloc(0)),
  ]);
}

// ICO with PNG-compressed entries (supported since Windows Vista).
function ico(sizes, shade) {
  const images = sizes.map((s) => render(s, shade));
  const header = Buffer.alloc(6); header.writeUInt16LE(0, 0); header.writeUInt16LE(1, 2); header.writeUInt16LE(sizes.length, 4);
  let offset = 6 + 16 * sizes.length;
  const entries = sizes.map((s, i) => {
    const e = Buffer.alloc(16);
    e[0] = s >= 256 ? 0 : s; e[1] = s >= 256 ? 0 : s; e[2] = 0; e[3] = 0;
    e.writeUInt16LE(1, 4); e.writeUInt16LE(32, 6);
    e.writeUInt32LE(images[i].length, 8); e.writeUInt32LE(offset, 12);
    offset += images[i].length;
    return e;
  });
  return Buffer.concat([header, ...entries, ...images]);
}

mkdirSync(outDir, { recursive: true });
writeFileSync(join(outDir, 'focusguard.ico'), ico([16, 24, 32, 48, 256], shader(EMERALD)));
writeFileSync(join(outDir, 'focusguard.png'), render(64, shader(EMERALD)));
writeFileSync(join(outDir, 'tray-ready.png'), render(32, shader(EMERALD)));
writeFileSync(join(outDir, 'tray-locked.png'), render(32, shader(CRIMSON)));
console.log(`Wrote app icons to ${outDir}`);
