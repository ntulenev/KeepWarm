import { createPage } from "./page.js";
import { showStatus } from "./public.js";

if (document.getElementById("public-dashboard")) showStatus(document);
else createPage(document, fetch);
