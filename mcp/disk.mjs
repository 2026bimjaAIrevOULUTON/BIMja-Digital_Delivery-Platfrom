// The PC's side of files that go in and out with a command (src/commands/files.js): reads the one file a chat named for a command
// that opens files, and saves what a command made, in the person's BIMja folder. Nothing there is ever overwritten or deleted.
import { existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { basename, extname, isAbsolute, join, normalize } from "node:path";
import { refuseFile } from "../src/commands/files.js";

const MAX = 380 * 1024 * 1024; // as base64 it still fits the local link's largest message
/** Where files are saved: the folder that BIMja uses for the person's files (the package's server says it), else Documents\BIMja. */
export const folder = () => process.env.BIMJA_FILES || join(homedir(), "Documents", "BIMja");
/** Where a file given by its name alone is looked for. */
const places = () => [folder(), join(homedir(), "Downloads"), join(homedir(), "Desktop"), join(homedir(), "Documents")];

/** The file a chat named for `command`: { name, base64 }. Throws with a reason the chat can pass on. */
export function readFor(command, file) {
  const given = String(file || "").trim().replace(/^"|"$/g, ""), no = refuseFile(command, given); if (no) throw new Error(no);
  // A network address could make Windows send the person's sign-in to another computer: a drive letter is needed.
  if (/^[\\/]{2}/.test(given) || /^[a-z][a-z0-9+.-]+:/i.test(given)) throw new Error("Give a file on this PC, with a drive letter, or a file name in Documents\\BIMja, Downloads or on the desktop.");
  const at = isAbsolute(given) ? normalize(given) : basename(given) === given ? places().map((d) => join(d, given)).find(existsSync) : "";
  if (!at || !existsSync(at) || !statSync(at).isFile()) throw new Error(`${given} was not found${isAbsolute(given) ? "" : ` in ${places().join(", ")}`}. Ask the person for the full path.`);
  const size = statSync(at).size; if (size > MAX) throw new Error(`${basename(at)} is ${Math.round(size / 1048576)} MB. More than ${MAX / 1048576} MB has to be opened in BIMja itself, with Import.`);
  return { name: basename(at), base64: readFileSync(at).toString("base64") };
}

/** Saves files and says where: [{ file, bytes }]. */
export function keep(files, dir = folder()) {
  return files.map((f) => {
    const data = f.base64 !== undefined ? Buffer.from(f.base64, "base64") : Buffer.from(f.text, "utf8"), name = basename(f.name.replace(/[<>:"/\\|?*\x00-\x1f]+/g, "-")), ext = /\.bimja\.json$/i.exec(name)?.[0] || extname(name), stem = name.slice(0, name.length - ext.length);
    mkdirSync(dir, { recursive: true });
    for (let n = 1; ; n++) { const at = join(dir, n === 1 ? name : `${stem} (${n})${ext}`); try { writeFileSync(at, data, { flag: "wx" }); return { file: at, bytes: data.length }; } catch (e) { if (e.code !== "EEXIST" || n > 5000) throw e; } }
  });
}
