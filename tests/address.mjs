// One address: every link in the code, pages, add-ins and packed plugin files is the repository and live app of package.json.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { address, strays } from "../scripts/set-address.mjs";
import { REPO } from "../src/app/repo-status.js";
import { HOSTED_APP } from "../mcp/link.mjs";
import { APP_URL } from "../src/field/media.js";

const { owner, name, app, repo } = address(), pkg = JSON.parse(readFileSync("package.json", "utf8"));
assert.deepEqual(strays().map((x) => `${x.file}:${x.line} ${x.found}`), [], "run: node scripts/set-address.mjs");
assert.equal(REPO, `${owner}/${name}`); assert.equal(HOSTED_APP, app); assert.equal(APP_URL, app); assert.equal(pkg.homepage, app); assert.equal(pkg.bugs.url, `${repo}/issues`);
assert.ok(readFileSync("revit/BIMja.Bridge/App.cs", "utf8").includes(`DefaultAppUrl = "${app}"`), "the Revit add-in opens the same app"); assert.ok(readFileSync("LICENSE", "utf8").includes(app) && readFileSync("README.md", "utf8").includes(`${repo}/releases/latest`));
console.log(`ok address: every link names ${repo} and ${app}`);
