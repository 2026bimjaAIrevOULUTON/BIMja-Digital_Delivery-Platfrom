// ---- a small XML reader (enough for BCF; no DTDs, no namespaces needed) ----
export function parseXML(s) {
  const root = { name: "#root", attrs: {}, children: [], text: "" }; const stack = [root]; let i = 0;
  const ent = (t) => t.replace(/&(#x[0-9a-f]+|#\d+|amp|lt|gt|quot|apos);/gi, (_, e) => ({ amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" }[e.toLowerCase()] ?? String.fromCodePoint(e[1].toLowerCase() === "x" ? parseInt(e.slice(2), 16) : parseInt(e.slice(1), 10))));
  while (i < s.length) {
    const lt = s.indexOf("<", i);
    if (lt < 0) break; if (lt > i) stack[stack.length - 1].text += ent(s.slice(i, lt));
    if (s.startsWith("<!--", lt)) { i = s.indexOf("-->", lt) + 3; continue; }
    if (s.startsWith("<![CDATA[", lt)) { const e = s.indexOf("]]>", lt); stack[stack.length - 1].text += s.slice(lt + 9, e); i = e + 3; continue; }
    if (s[lt + 1] === "?" || s[lt + 1] === "!") { i = s.indexOf(">", lt) + 1; continue; }
    const gt = s.indexOf(">", lt); if (gt < 0) throw new Error("malformed XML");
    const raw = s.slice(lt + 1, gt);
    if (raw[0] === "/") { const n = raw.slice(1).trim(); const top = stack.pop(); if (top.name !== n) throw new Error(`malformed XML: </${n}> closes <${top.name}>`); i = gt + 1; continue; }
    const selfClose = raw.endsWith("/"); const body = selfClose ? raw.slice(0, -1) : raw; const m = body.match(/^([\w:.-]+)/); if (!m) throw new Error("malformed XML tag");
    const node = { name: m[1].replace(/^.*:/, ""), attrs: {}, children: [], text: "" };
    for (const a of body.slice(m[1].length).matchAll(/([\w:.-]+)\s*=\s*("([^"]*)"|'([^']*)')/g)) node.attrs[a[1].replace(/^.*:/, "")] = ent(a[3] ?? a[4]);
    stack[stack.length - 1].children.push(node); if (!selfClose) stack.push(node); i = gt + 1;
  }
  if (stack.length !== 1) throw new Error("malformed XML: unclosed tags");
  return root.children[0];
}
