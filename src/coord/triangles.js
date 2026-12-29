// The triangles of an opened model, for the clash worker. Apart from clash.js, which only the worker and clashes by zone need.
/** World-space triangles for every element of an opened model (src/ifc.js openModel output). Y-up as web-ifc gives it. */
export function trianglesFromModel(model, { offset = [0, 0, 0] } = {}) {
  const out = new Map();
  for (const m of model.meshes) {
    const list = [];
    for (const g of m.geometries) {
      const M = g.matrix; const P = g.positions, I = g.index; const arr = new Float64Array(I.length * 3);
      for (let k = 0; k < I.length; k++) { const j = I[k] * 3, x = P[j], y = P[j + 1], z = P[j + 2];
        arr[k * 3] = M[0] * x + M[4] * y + M[8] * z + M[12] - offset[0]; arr[k * 3 + 1] = M[1] * x + M[5] * y + M[9] * z + M[13] - offset[1]; arr[k * 3 + 2] = M[2] * x + M[6] * y + M[10] * z + M[14] - offset[2]; }
      list.push(arr);
    }
    const total = list.reduce((s, a) => s + a.length, 0), t = new Float64Array(total); let p = 0; for (const a of list) { t.set(a, p); p += a.length; }
    out.set(m.expressID, t);
  }
  return out;
}
