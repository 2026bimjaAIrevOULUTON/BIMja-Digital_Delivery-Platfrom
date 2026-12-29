// Reading a ZIP, kept apart from writing one so that it loads only when a file is opened.
async function inflateRaw(data) {
  const ds = new DecompressionStream("deflate-raw"); const w = ds.writable.getWriter(); w.write(data); w.close();
  return new Uint8Array(await new Response(ds.readable).arrayBuffer());
}
/** Uint8Array -> Map(name -> Uint8Array). Uses the central directory; refuses anything malformed with an Error. */
export async function unzip(buf) {
  const b = buf instanceof Uint8Array ? buf : new Uint8Array(buf); const v = new DataView(b.buffer, b.byteOffset, b.byteLength);
  let eocd = -1; for (let i = b.length - 22; i >= Math.max(0, b.length - 66000); i--) if (v.getUint32(i, true) === 0x06054b50) { eocd = i; break; }
  if (eocd < 0) throw new Error("not a zip file (no end record)");
  const n = v.getUint16(eocd + 10, true); let p = v.getUint32(eocd + 16, true); const out = new Map(); const dec = new TextDecoder();
  for (let k = 0; k < n; k++) {
    if (p + 46 > b.length || v.getUint32(p, true) !== 0x02014b50) throw new Error("corrupt zip directory");
    const method = v.getUint16(p + 10, true), csize = v.getUint32(p + 20, true), nlen = v.getUint16(p + 28, true), xlen = v.getUint16(p + 30, true), clen = v.getUint16(p + 32, true), lho = v.getUint32(p + 42, true);
    const name = dec.decode(b.subarray(p + 46, p + 46 + nlen));
    if (lho + 30 > b.length || v.getUint32(lho, true) !== 0x04034b50) throw new Error(`corrupt zip entry ${name}`);
    const start = lho + 30 + v.getUint16(lho + 26, true) + v.getUint16(lho + 28, true), data = b.subarray(start, start + csize);
    if (start + csize > b.length) throw new Error(`truncated zip entry ${name}`);
    if (!name.endsWith("/")) out.set(name, method === 0 ? data : method === 8 ? await inflateRaw(data) : (() => { throw new Error(`unsupported zip method ${method}`); })());
    p += 46 + nlen + xlen + clen;
  }
  return out;
}
