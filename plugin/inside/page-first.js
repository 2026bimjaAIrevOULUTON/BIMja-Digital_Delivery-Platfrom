// First thing on the one-file page. A chat shows it in a closed frame: no address of its own, no storage, no way out. What is
// missing there is answered from the page itself, so the app starts the same way everywhere.
(function () {
  var memory = function () { var m = new Map(); return { getItem: function (k) { return m.has(String(k)) ? m.get(String(k)) : null; }, setItem: function (k, v) { m.set(String(k), String(v)); }, removeItem: function (k) { m.delete(String(k)); }, clear: function () { m.clear(); }, key: function (i) { return Array.from(m.keys())[i] || null; }, get length() { return m.size; } }; };
  ["localStorage", "sessionStorage"].forEach(function (n) { try { window[n].getItem("x"); } catch (e) { try { Object.defineProperty(window, n, { value: memory(), configurable: true }); } catch (f) { /* the app does without */ } } });
  var bytes = function (b64) { var s = atob(b64), u = new Uint8Array(s.length); for (var i = 0; i < s.length; i++) u[i] = s.charCodeAt(i); return u; }, answer = function (u, type) { return new Response(u, { status: 200, headers: { "content-type": type } }); }, real = window.fetch;
  window.__bimjaWasm = function () { return bytes(document.getElementById("bimja-wasm").textContent); };
  window.fetch = function (input, init) { var url = String(input && input.url || input), d = /^data:([^;,]*)(;base64)?,/.exec(url);
    if (/wasm\/web-ifc\.wasm$/.test(url)) return Promise.resolve(answer(window.__bimjaWasm(), "application/wasm")); if (d) return Promise.resolve(answer(d[2] ? bytes(url.slice(d[0].length)) : decodeURIComponent(url.slice(d[0].length)), d[1] || "text/plain"));
    return real.call(window, input, init); };
})();
