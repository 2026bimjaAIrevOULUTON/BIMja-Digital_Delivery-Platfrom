// Last thing on the one-file page: opens the project that the chat put into it, and does steps for plugin/inside/browser.mjs.
const wait = async (f) => { for (let i = 0; i < 400; i++) { const v = f(); if (v) return v; await new Promise((r) => setTimeout(r, 50)); } return null; };
const inside = window.__bimjaInside = { ready: (async () => {
  if (!(await wait(() => window.bimja?.run && window.__bimjaReplay))) return "The 3D view could not start here."; await window.__bimjaKernel;
  let project = null; try { project = JSON.parse(document.getElementById("bimja-project").textContent); } catch (e) { return `The project in this page cannot be read: ${e.message}`; }
  if (project) { const r = window.__bimjaReplay.open(project); if (!r.ok) return `The project in this page was refused: ${r.refusals[0].message}`; await window.bimja.run("camera", {}, { actor: "human" }); document.title = `${project.model?.name || "BIMja project"}: BIMja`; }
  else if (location.hash === "#follow") window.__bimjaReplay.invite();
  return "";
})(), async step({ name, args = {}, file, dryRun }) {
  const { fileArgs, filed } = window.__bimjaFiles || {}, bus = window.__bimjaBus;
  try { const given = file ? { ...(await fileArgs(name, file, { bus })), ...args } : args, r = await window.bimja.run(name, given, dryRun ? { dry_run: true, actor: "agent:chat" } : { apply: true, actor: "agent:chat" }); if (file) filed(name, file, r, { bus }); return { ok: r.ok, data: r.data, refusals: r.refusals }; }
  catch (e) { return { ok: false, refusals: [{ code: "bad_arg", message: e.message }] }; }
} };
