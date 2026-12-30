import { elements } from "./ui.js";
import { capacity } from "./capacity.js";
import { range } from "./recurring.js";
import { preview, interval } from "./format.js";

// Textareas display CRLF and bare CR as LF. Keep the saved spelling until the user edits it.
/** @param {string|null|undefined} original @param {string} current */
export function wireText(original, current) {
    return original?.replace(/\r\n?/g, "\n") === current ? original : current;
}

/** @param {Document} doc @param {HTMLDialogElement} dialog @param {import("./types").Job} job
 * @param {import("./types").Command} command @param {(value:import("./types").Job)=>void} saved
 * @param {import("./types").Request} request @param {()=>boolean} current @param {boolean} [example] */
export function edit(doc, dialog, job, command, saved, request, current, example = false) {
    const {el} = elements(doc);
    const form = doc.createElement("form");
    form.className = "editor";
    form.innerHTML = `<h2></h2>
      <label>Name<input name="name" maxlength="100" required placeholder="Reports API"></label>
      <label>Portal<input name="portal" maxlength="80" placeholder="Ungrouped"></label>
      <label>Description<textarea name="description" rows="2" maxlength="500" required
        placeholder="Why should this request run?"></textarea></label>
      <div class="request"><label>Method<select name="method"><option>GET</option><option>POST</option>
        <option>PUT</option><option>DELETE</option></select></label>
      <label>Request URL<input name="url" type="url" required maxlength="2048" placeholder="https://"></label></div>
      <small>Keep credentials out of the URL, payload and description.</small>
      <div class="payload" hidden><label>Body format<select name="contentType">
        <option value="application/json">JSON</option><option value="text/plain">Plain text</option></select></label>
        <label>Payload (optional, 64 KiB)<textarea name="body" rows="4" spellcheck="false"></textarea></label>
        <small>Use an idempotent handler. A timed-out write may have taken effect.</small></div>
      <div class="schedule"><label>Repeat every<input name="count" type="number" step="1" min="1" required></label>
        <label>Unit<select name="unit"><option value="1">Seconds</option><option value="60">Minutes</option>
        <option value="3600">Hours</option></select></label>
        <label>Timeout (s)<input name="timeoutSeconds" type="number" min="1" max="120" required></label></div>
      <small>10 seconds to 24 hours. Slots are skipped if a request is still running.</small>
      <details><summary>Response checks and retries</summary>
        <div class="schedule">
          <label>Expected status<input name="expectedCode" type="number" min="100" max="599" placeholder="Any 2xx"></label>
          <label>Slow above (ms)<input name="slowMs" type="number" min="1" max="120000"></label>
          <label>GET retries<input name="retries" type="number" min="0" max="2"></label>
        </div>
        <label>Required text<textarea rows="1" spellcheck="false" name="contains" maxlength="512"></textarea></label>
        <label>JSON path<textarea rows="1" spellcheck="false" name="jsonPath" placeholder="service.status" maxlength="512"></textarea></label>
        <label>Expected JSON value<textarea rows="1" spellcheck="false" name="jsonValue" maxlength="512"></textarea></label>
        <small>Checks are case-sensitive. A slow response counts as a failure. All attempts share one timeout.</small>
      </details>
      <output></output><p role="alert"></p>
      <div class="actions"><button value="paused">Save paused</button>
        <button value="preview">Preview schedule</button>
        <button class="primary" value="enabled">Save and enable</button></div>`;
    form.querySelector("h2").textContent = job ? "Edit job" : "Add job";
    /** @param {string} key */
    const input = key => /** @type {HTMLInputElement} */(form.elements.namedItem(key));
    let method = job?.method || "GET";
    const seconds = job?.intervalSeconds || 300;
    const unit = seconds % 3600 === 0 ? 3600 : seconds % 60 === 0 ? 60 : 1;
    const values = { name:job?.name, portal:job?.portal, description:job?.description, method, url:job?.url,
        timeoutSeconds:job?.timeoutSeconds || 10, count:seconds/unit, unit, body:job?.body,
        contentType:job?.contentType || "application/json" };
    const checks = { expectedCode:job?.expectedCode, slowMs:job?.slowMs, retries:job?.retries || 0,
        contains:job?.contains, jsonPath:job?.jsonPath, jsonValue:job?.jsonValue };
    Object.assign(values,checks);
    if (example && !job) Object.assign(values,{
        name:"GitHub Status",portal:"Examples",description:"Check the overall status reported by GitHub.",
        url:"https://www.githubstatus.com/api/v2/status.json",method:"GET",count:10,unit:60,
        timeoutSeconds:10,expectedCode:200,jsonPath:"status.indicator",jsonValue:"none",retries:0
    });
    for (const [k,v] of Object.entries(values)) input(k).value = String(v ?? "");
    const output = form.querySelector("output");
    const alert = form.querySelector("p");
    const delay = () => Number(input("count").value) * Number(input("unit").value);
    const supportsBody = () => ["POST","PUT"].includes(method);
    let discarded = false;
    function payload() {
        if (!supportsBody()) return null;
        const text = input("body").value;
        if (discarded || job?.body == null) return text || null;
        return text || job.body === "" ? wireText(job.body, text) : null;
    }
    function update() {
        alert.textContent = "";
        method = input("method").value;
        input("retries").disabled = method !== "GET";
        if (input("retries").disabled) input("retries").value = "0";
        form.querySelector(".payload").toggleAttribute("hidden", !supportsBody());
        const url = preview(input("url").value);
        const duration = delay();
        output.replaceChildren(el("code", method + " " + (url || "Enter a valid request URL")));
        if (duration >= 10 && duration <= 86400 && Number.isInteger(duration)) {
            output.append(el("small","Every " + interval(duration) + " · Preview to check worker capacity."));
        } else output.append(el("span","Choose a valid interval."));
    }
    input("method").oninput = () => {
        if (["GET","DELETE"].includes(input("method").value) && payload() !== null) {
            if (confirm("Discard the existing payload?")) {
                discarded = true;
                input("body").value = "";
            } else input("method").value = method;
        }
    };
    form.oninput = update;
    update();
    form.onsubmit = async event => {
        event.preventDefault();
        const action = /** @type {HTMLButtonElement} */(event.submitter)?.value;
        const enabled = action === "enabled" || action === "preview";
        const body = payload();
        const jsonPath = wireText(job?.jsonPath, input("jsonPath").value) || null;
        const data = { name:input("name").value, portal:input("portal").value, description:input("description").value,
            method, url:input("url").value, intervalSeconds:delay(),
            timeoutSeconds:Number(input("timeoutSeconds").value),
            expectedCode:input("expectedCode").valueAsNumber || null,
            slowMs:input("slowMs").valueAsNumber || null, retries:Number(input("retries").value),
            contains:wireText(job?.contains, input("contains").value) || null, jsonPath,
            jsonValue:jsonPath ? wireText(job?.jsonValue, input("jsonValue").value) : null,
            enabled, body, contentType:body == null ? null : input("contentType").value };
        const controls = form.querySelectorAll("input,textarea,select,button");
        controls.forEach(c => c.setAttribute("disabled",""));
        try {
            if (!Number.isSafeInteger(delay()) || delay() < 10 || delay() > 86400)
                throw new Error("Choose a whole interval from 10 to 86,400 seconds.");
            if (enabled) {
                const plan = await request("jobs/preview","POST",{ids:job ? [job.id] : [],draft:data});
                if (!current() || !dialog.open || !form.isConnected) return;
                const warning = plan.maintenance ?
                    "This job inherits maintenance from " + plan.maintenance.portal + " · " +
                    range(plan.maintenance) + ". Scheduled checks will be skipped during maintenance." : "";
                const description = [capacity(plan,data.intervalSeconds),warning].filter(Boolean).join(" ");
                alert.textContent = "";
                output.replaceChildren(el("div",description,plan.missed ? "danger" : ""));
                if (action === "preview" ||
                    ((warning || plan.missed) && !confirm(description + "\nEnable anyway?"))) return;
            } else if (!job || data.portal.trim() !== job.portal) {
                const portal = data.portal.trim() || "Ungrouped";
                const calendar = await request("settings/maintenance?portal=" + encodeURIComponent(portal));
                if (!current() || !dialog.open || !form.isConnected) return;
                if ((calendar.windows.length || calendar.series[0]?.enabled) &&
                    !confirm("This job inherits maintenance from " + portal + " when enabled. Save paused?")) return;
            }
            alert.textContent = "Saving…";
            const result = await command(job ? "jobs/" + job.id : "jobs", job ? "PUT" : "POST", job?.revision, data);
            alert.textContent = "";
            if (result) saved(result);
        } catch (reason) {
            const field = Object.keys(reason.errors || {})[0];
            alert.textContent = (field ? field + " · " : "") + reason.message;
        } finally { controls.forEach(c => c.removeAttribute("disabled")); input("retries").disabled = method !== "GET"; }
    };
    dialog.append(form);
    input("name").focus();
}
