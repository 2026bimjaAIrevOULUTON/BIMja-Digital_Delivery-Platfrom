// Clash runs off the main thread (anything over 50 ms belongs in a worker).
import { clashJob } from "./clash.js";
self.onmessage = (e) => self.postMessage(clashJob(e.data));
