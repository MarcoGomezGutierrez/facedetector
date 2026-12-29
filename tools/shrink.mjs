// Reduce un modelo ONNX a la cuarta parte: guarda cada peso en 8 bits, con una escala por canal,
// y añade al principio las operaciones que lo devuelven a su valor. Solo usa operaciones antiguas (Cast y Mul),
// que entienden todas las versiones de Windows. Uso: node tools/shrink.mjs original.onnx reducido.onnx
import fs from 'node:fs';

const [, , from, to] = process.argv;
if (!to) { console.error('Uso: node tools/shrink.mjs original.onnx reducido.onnx'); process.exit(1); }

function* fields(b) {
  let p = 0;
  const varint = () => { let r = 0n, s = 0n, c; do { c = b[p++]; r |= BigInt(c & 127) << s; s += 7n; } while (c & 128); return r; };
  while (p < b.length) {
    const start = p, tag = Number(varint()), kind = tag & 7;
    let value;
    if (kind === 0) value = varint();
    else if (kind === 2) { const n = Number(varint()); value = b.subarray(p, p + n); p += n; }
    else if (kind === 5) { value = b.subarray(p, p + 4); p += 4; }
    else if (kind === 1) { value = b.subarray(p, p + 8); p += 8; }
    else throw new Error('Campo desconocido');
    yield { id: tag >> 3, kind, value, raw: b.subarray(start, p) };
  }
}
const num = v => { v = BigInt(v); const o = []; do { o.push(Number(v & 127n) | (v > 127n ? 128 : 0)); v >>= 7n; } while (v); return Buffer.from(o); };
const int = (id, v) => Buffer.concat([num(id << 3), num(v)]);
const bytes = (id, v) => { v = Buffer.isBuffer(v) ? v : Buffer.from(v); return Buffer.concat([num(id << 3 | 2), num(v.length), v]); };
const node = (op, input, output, extra = []) => bytes(1, Buffer.concat([...input.map(x => bytes(1, x)), bytes(2, output), bytes(3, output + '/' + op), bytes(4, op), ...extra]));
const tensor = (name, dims, type, raw) => bytes(5, Buffer.concat([...dims.map(d => int(1, d)), int(2, type), bytes(8, name), bytes(9, raw)]));

function read(t) {
  const r = { dims: [], type: 0, name: '', data: null };
  for (const f of fields(t)) {
    if (f.id === 1) { if (f.kind === 0) r.dims.push(Number(f.value)); else { let v = 0, s = 0; for (const c of f.value) { v += (c & 127) * 2 ** s; s += 7; if (!(c & 128)) { r.dims.push(v); v = s = 0; } } } }
    else if (f.id === 2) r.type = Number(f.value);
    else if (f.id === 8) r.name = f.value.toString();
    else if ((f.id === 9 || f.id === 4) && f.kind === 2) r.data = f.value;
  }
  return r;
}

const model = fs.readFileSync(from), out = [];
let small = 0, kept = 0;
for (const f of fields(model)) {
  if (f.id !== 7) { out.push(f.raw); continue; }
  const first = [], rest = [], tensors = [], gone = new Set();
  for (const g of fields(f.value)) {
    if (g.id !== 5) { rest.push(g); continue; }
    const t = read(g.value), count = t.dims.reduce((a, b) => a * b, 1);
    if (t.type !== 1 || t.dims.length < 2 || count < 4096 || t.data?.length !== count * 4) { tensors.push(g.raw); kept++; continue; }
    const w = new Float32Array(t.data.buffer.slice(t.data.byteOffset, t.data.byteOffset + count * 4)), rows = t.dims[0], size = count / rows;
    const q = Buffer.alloc(count), scale = Buffer.alloc(rows * 4);
    for (let r = 0; r < rows; r++) {
      let top = 0;
      for (let i = r * size; i < (r + 1) * size; i++) top = Math.max(top, Math.abs(w[i]));
      const s = top / 127 || 1;
      scale.writeFloatLE(s, r * 4);
      for (let i = r * size; i < (r + 1) * size; i++) q.writeInt8(Math.max(-127, Math.min(127, Math.round(w[i] / s))), i);
    }
    tensors.push(tensor(t.name + '_q', t.dims, 3, q), tensor(t.name + '_s', [rows, ...t.dims.slice(1).map(() => 1)], 1, scale));
    first.push(node('Cast', [t.name + '_q'], t.name + '_f', [bytes(5, Buffer.concat([bytes(1, 'to'), int(3, 1), int(20, 2)]))]), node('Mul', [t.name + '_f', t.name + '_s'], t.name));
    gone.add(t.name); small++;
  }
  // Los modelos antiguos declaran también los pesos como entradas: si se quedaran, estarían repetidos.
  const name = b => { for (const x of fields(b)) if (x.id === 1) return x.value.toString(); };
  const graph = rest.filter(g => g.id !== 11 || !gone.has(name(g.value))).map(g => g.raw);
  out.push(bytes(7, Buffer.concat([...first, ...graph, ...tensors])));
}
fs.writeFileSync(to, Buffer.concat(out));
console.log(`${small} pesos reducidos, ${kept} sin cambios: de ${(model.length / 1e6).toFixed(0)} a ${(fs.statSync(to).size / 1e6).toFixed(0)} MB`);
