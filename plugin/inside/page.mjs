// The BIMja page as one file (scripts/pack-inside.mjs): where a project is put into it.
export const MARK = '<script type="application/json" id="bimja-project">null</script>';
/** The page with `project` (what save returns) inside. "<" is written as \u003c, so nothing in a project can end the script. */
export function withProject(html, project) { if (!html.includes(MARK)) throw new Error("This page has no place for a project."); return project ? html.replace(MARK, () => MARK.replace("null", () => JSON.stringify(project).replace(/</g, "\\u003c"))) : html; }
