// BIMja's three tools as the page's own (WebMCP, https://webmachinelearning.github.io/webmcp/): a browser that is worked by a chat,
// such as the one built into ChatGPT's desktop app (https://learn.chatgpt.com/docs/webmcp), finds them on the open BIMja page and
// works in it with nothing installed. No address is contacted and nothing leaves the page here; loaded only where the browser has
// document.modelContext. The browser itself asks the person and reviews each call.
import { downloadFiles } from "./agent-files.js";
import { TOOLS, callTool } from "./chatgpt-tools.js";

const ABOUT = { bimja_connect: "Say what is in the BIMja project open on this page: BIMja is a building model app, from brief to handover. Use this first, before the first change." };
export async function offerTools({ context = document.modelContext, run, direct = () => false, onUse = () => {} }) {
  if (typeof context?.registerTool !== "function") return 0; let n = 0;
  for (const t of TOOLS) try {
    await context.registerTool({ name: t.name, description: ABOUT[t.name] || t.description, inputSchema: t.inputSchema, annotations: { readOnlyHint: t.annotations.readOnlyHint },
      async execute(args) { onUse(); const r = await callTool(t.name, args, { run, direct, keep: downloadFiles }); return JSON.parse(r.content[0].text); } }); n++;
  } catch (e) { console.warn(`BIMja: the browser did not take the tool ${t.name}:`, e.message); }
  return n;
}
