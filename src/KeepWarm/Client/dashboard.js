import { combineRuns, exportUrl } from "./runPages.js";
import { manage } from "./manage.js";
import { publicationControl } from "./publication.js";
import { createGuide } from "./guide.js";
import { elements } from "./ui.js";
import { edit } from "./editor.js";
import { capacity } from "./capacity.js";
import { incidents } from "./incidents.js";
import { warmingPanel } from "./warming.js";
import { createViews } from "./views.js";
import { filterJobs, interval, time } from "./format.js";

/** @typedef {import("./types").State} State */
/** @typedef {import("./types").Job} Job */
/** @typedef {import("./types").EventRow} Run */

/** @param {Document} doc @param {Element} root @param {import("./types").Request} request
 * @param {string} version @param {boolean} readOnly @param {()=>Promise<void>} logout */
export function mount(doc, root, request, version, readOnly, logout) {
    const {button,el} = elements(doc);
    root.innerHTML = `<aside>
      <div class="brand"><img src="/coil.svg" width="44" height="44" alt="">KeepWarm</div>
      <nav>
        <a href="#dashboard"><svg viewBox="0 0 20 20"><path d="M2 2h6v7H2zM12 2h6v4h-6zM2 13h6v5H2zM12 10h6v8h-6z"/></svg>Dashboard</a>
        <a href="#jobs"><svg viewBox="0 0 20 20"><path d="M2 4h2m4 0h10M2 10h2m4 0h10M2 16h2m4 0h10"/></svg>Jobs</a>
        <a href="#history"><svg viewBox="0 0 20 20"><path d="M2 3v5h5M2 8a8 8 0 1 1 1 7M10 5v6l4 2"/></svg>Run history</a>
      </nav>
      <footer><b id="instance"></b><small id="release"></small>
        <button id="logout">Sign out</button></footer>
    </aside>
    <main id="workspace">
      <header><div><h1></h1><div id="status"></div></div>
        <div class="actions"><button id="settings">Settings</button><button id="refresh" aria-label="Refresh" title="Refresh">↻</button>
          <button class="primary" id="add">+ Add job</button></div></header>
      <div class="line tools"><small id="updated" role="status"></small><div id="windows"></div></div>
      <p role="alert" id="message"></p><div id="report"></div>
      <div id="groups"></div><div id="filters"></div><div id="list"></div>
    </main>
    <dialog aria-label="Details"></dialog>`;
    /** @param {string} id */
    const get = id => doc.getElementById(id);
    const dialog = root.querySelector("dialog");
    const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    const windows = get("windows");
    get("release").textContent = "KeepWarm v" + version;
    get("logout").onclick = logout;
    if (readOnly) {
        get("add").remove();
        get("settings").hidden = true;
        get("release").append(" · Read only");
    }
    /** @type {State} */
    let state;
    let reading = false, lastRead = 0;
    const dayMs = 24 * 60 * 60 * 1000;
    const longReportRefreshMs = 5 * 60 * 1000;
    let editorSession = 0;
    let serial = 0, closed = false, editing = false, pending = false;
    let section = "", range = "1h", selected = "", kind = "";
    let params = new URLSearchParams();
    /** @type {string|undefined} */
    let cursor;
    /** @type {Run[]} */
    let events = [];
    /** @type {string} */
    let loadedPage;
    let pinned = false;
    let refreshedAt = "";
    const views = createViews(doc,open,showRuns);
    /** @param {Record<string,string>} data */
    function showRuns(data) {
        const query = summaryQuery();
        if (data.window) { query.delete("from"); query.delete("to"); }
        for (const [key,value] of Object.entries(data)) query.set(key,value);
        location.hash = "history?" + query;
    }
    const guide = createGuide(doc,root,dialog,readOnly,page => {
        const query = summaryQuery();
        location.hash = page + "?" + query;
    },() => editor(undefined,true));
    /** @param {string} view @param {Record<string,string>} [data] */
    function go(view, data = {}) {
        location.hash = view + "?" + new URLSearchParams({window:range,...data});
    }
    /** @param {string} type @param {string} id */
    function open(type,id) {
        const query = new URLSearchParams(params);
        query.set("detail",type);
        query.set("id",id);
        history.pushState({detail:true},"","#" + section + "?" + query);
        navigate();
    }
    function close() {
        if (history.state?.detail) history.back();
        else {
            params.delete("detail");
            params.delete("id");
            history.replaceState(null,"","#" + section + "?" + params);
            navigate();
        }
    }
    function navigate() {
        if (closed) return;
        editorSession++;
        const [view,query] = location.hash.slice(1).split("?");
        const next = ["jobs","history"].includes(view) ? view : "dashboard";
        const changed = section !== next;
        section = next;
        params = new URLSearchParams(query);
        kind = params.get("detail");
        selected = params.get("id");
        range = params.get("window") || "1h";
        if (!kind || changed) dialog.close();
        if (!kind && dialog.childElementCount) dialog.replaceChildren();
        if (changed) {
            state = undefined;
            pinned = false;
            events = [];
            cursor = loadedPage = undefined;
            get("list").replaceChildren();
            get("report").replaceChildren();
        }
        editing = false;
        root.querySelector("h1").textContent = section === "history" ? "Run history" :
            section === "jobs" ? "Jobs" : "Dashboard";
        root.querySelectorAll("nav a").forEach(a =>
            a.classList.toggle("current",a.getAttribute("href") === "#" + section));
        controls();
        refresh(false,true);
    }
    /** @param {string} key @param {string} value */
    function update(key,value) {
        if (value) params.set(key,value); else params.delete(key);
        cursor = loadedPage = undefined;
        history.replaceState(null,"","#" + section + "?" + params);
        if (key === "portal" || key === "window") return;
        if (section !== "history" && state) render(new Set());
        else refresh();
    }
    function controls() {
        windows.replaceChildren(...["1h","6h","24h","7d"].map(w => button(w,() => {
            params.delete("from"); params.delete("to");
            range = w; update("window",w); controls(); refresh();
        },w === range && !params.has("from") ? "chosen" : "")));
        windows.append(button("Custom",custom,params.has("from") ? "chosen" : ""));
        const bar = get("filters");
        bar.replaceChildren();
        /** @param {string} key @param {string} label @param {string[]} values */
        function select(key,label,values) {
            const node = doc.createElement("select");
            node.name = key;
            node.ariaLabel = label;
            node.add(new Option(label,""));
            for (const value of values) node.add(new Option(value,value));
            node.value = params.get(key) || "";
            node.onchange = () => update(key,node.value);
            bar.append(node);
        }
        if (section === "history") {
            select("jobId","All jobs",[]);
            select("trigger","Any trigger",["manual","scheduled"]);
            select("outcome","Any outcome",["success","failure","skipped","cancelled"]);
            const code = doc.createElement("input");
            code.type = "number"; code.min = "100"; code.max = "599";
            code.placeholder = code.ariaLabel = "HTTP code";
            code.value = params.get("code");
            code.onchange = () => update("code",code.value);
            bar.append(code);
            if (params.get("from")) bar.append(button(time(params.get("from")) + " – " +
                time(params.get("to")) + " ×",() => {
                    params.delete("from"); update("to",""); controls();
                }));
        } else {
            const search = doc.createElement("input");
            search.type = "search";
            search.placeholder = search.ariaLabel = "Search jobs";
            search.value = params.get("q") || "";
            search.oninput = () => update("q",search.value);
            bar.append(search);
            select("method","All methods",["GET","POST","PUT","DELETE"]);
            select("enabled","Any state",["Enabled","Paused"]);
            select("outcome","Any outcome",["success","failure","never"]);
        }
        if (section === "history") {
            const csv = doc.createElement("button");
            csv.type = "button";
            csv.textContent = "Export CSV";
            csv.id = "export-runs";
            csv.disabled = true;
            bar.append(csv);
        } else {
            const report = button("Portal report",portalReport,"link");
            report.id = "portal-report";
            bar.append(report);
        }
        const timeline = button("Incidents",() => {
            editing = true;
            showDialog("incidents");
            const query = summaryQuery();
            if (section === "history" && params.get("jobId")) query.set("jobId",params.get("jobId"));
            const box = el("div","","incidents");
            dialog.append(box);
            incidents(doc,box,request,query,id => open("run",id));
        },"link");
        timeline.id = "incidents";
        bar.append(timeline);
        if (section === "jobs" && !readOnly) {
            const bulk = button("Manage jobs",() => {
                if (!state || pending) return;
                editing = true;
                showDialog("manage");
                manage(doc,dialog,filterJobs(state.jobs,params),command,request,value => pending = value);
            });
            bulk.id = "manage-jobs";
            bar.append(bulk);
        }
        bar.append(button("Clear filters",() => go(section),"link"));
    }
    async function portalReport() {
        editing = true;
        showDialog("report");
        dialog.append(el("h2","Portal report"),el("small","Availability · Mean and p95 latency"));
        const box = el("div");
        dialog.append(box);
        try {
            const query = summaryQuery();
            query.delete("portal");
            const rows = await request("portals?" + query);
            if (!rows.length) box.append(el("p","No runs in this range"));
            for (const r of rows) box.append(el("h3",r.portal),el("p",
                (r.rate == null ? "—" : r.rate + "%") + " · " + r.success + " passed · " + r.failed +
                " failed · " + r.skipped + " skipped"),el("small",r.average == null ? "No durations" :
                r.average + " ms mean · " + r.p95 + " ms p95"));
        } catch { box.textContent = "Report unavailable"; }
    }
    /** @type {import("./types").Command} */
    async function command(path,method,revision,data) {
        /** @type {Record<string,string>} */
        const headers = {};
        if (revision) headers["If-Match"] = '"' + revision + '"';
        if (path.endsWith("/run")) headers["Idempotency-Key"] = crypto.randomUUID();
        try { return await request(path,method,data,headers); }
        catch (error) {
            const c = error.confirmation;
            if (!c) throw error;
            const promptText = c.action === "remove" ?
                "Remove the local schedule “" + c.name + "”? No request will be sent." :
                c.method + " " + c.url + "\n" + c.description + "\n" +
                (c.action === "run" ? "Once" : "Every " + interval(c.intervalSeconds)) +
                " · This can change remote data.";
            if (c.typed) {
                if (prompt(promptText + "\nType the job name to confirm: " + c.name) !== c.name) return;
                headers["X-Job-Name"] = encodeURIComponent(c.name);
            } else if (!confirm(promptText)) return;
            headers["X-Confirmation"] = c.token;
            return request(path,method,data,headers);
        }
    }
    /** @param {Job} [job] @param {boolean} [example] */
    async function editor(job,example = false) {
        if (pending || readOnly || (example && dialog.open)) return;
        const session = ++editorSession;
        const current = () => session === editorSession && editing && !closed;
        editing = true;
        try {
            const draft = job ? await request("jobs/" + job.id) : null;
            if (!current()) return;
            showDialog("editor",example);
            edit(doc,dialog,draft,async (...args) => {
                if (!current() || !dialog.open) return;
                pending = true;
                try { return await command(...args); }
                finally { pending = false; }
            },saved => {
                if (!current()) return;
                editing = false;
                dialog.close();
                if (example && !saved.enabled) open("job",saved.id);
                else refresh();
            },request,current,example);
        } catch { if (current()) { editing = false; expired(); } }
    }
    /** @param {Job} job @param {string} verb */
    async function act(job,verb) {
        if (pending) return;
        pending = true;
        dialog.querySelectorAll("button").forEach(b => { if (!b.closest("#pip")) b.disabled = true; });
        try {
            if (verb === "resume") {
                const session = editorSession;
                const plan = await request("jobs/preview","POST",{ids:[job.id]});
                if (session !== editorSession || closed || !dialog.open ||
                    !confirm(capacity(plan,job.intervalSeconds) + "\nResume " + job.name + "?")) return;
            }
            const remove = verb === "remove";
            const result = await command("jobs/" + job.id + (remove ? "" : "/" + verb),
                remove ? "DELETE" : "POST",job.revision);
            if (remove && result === null) close();
            if (verb === "run" && result) open("run",result.id);
        } catch (error) {
            const alert = el("p",error.message);
            alert.role = "alert";
            dialog.prepend(alert);
            await new Promise(resolve => setTimeout(resolve,2500));
        } finally { pending = false; refresh(); }
    }
    function dismiss() {
        if (pending) return;
        if (editing) { editorSession++; editing = false; dialog.close(); refresh(); }
        else close();
    }
    /** @param {string} scope @param {boolean} [example] */
    function showDialog(scope,example = false) {
        dialog.dataset.guide = scope;
        dialog.dataset.example = String(example);
        const x = button("×",dismiss,"close");
        x.ariaLabel = "Close";
        for (const child of Array.from(dialog.children)) if (child.id !== "pip") child.remove();
        dialog.prepend(x);
        if (!dialog.open) dialog.showModal();
        queueMicrotask(guide.sync);
    }
    dialog.oncancel = event => { event.preventDefault(); dismiss(); };
    function expired() {
        showDialog("missing");
        dialog.append(el("h2","Details unavailable"),el("p",
            "The job was removed or this run is outside retained history."),
            button("Back to dashboard",() => go("dashboard")));
    }
    /** @param {State} snapshot */
    function details(snapshot) {
        const j = snapshot.jobs[0];
        if (!j) return expired();
        showDialog("job");
        const actions = el("div","","actions");
        const remove = button("Remove job",() => act(j,"remove"),"danger");
        remove.disabled = j.enabled || !!j.active;
        const run = button("Run now",() => act(j,"run"),"primary");
        run.id = "run-once";
        run.disabled = !!j.active;
        actions.append(button("Edit",() => editor(j)),
            button(j.enabled ? "Pause" : "Resume",() => act(j,j.enabled ? "pause" : "resume")),
            run, remove);
        dialog.append(views.jobDetail(snapshot));
        if (readOnly) return;
        dialog.append(actions);
        if (remove.disabled) dialog.append(el("small","Pause and wait for active work before removal."));
    }
    /** @param {Set<string>} arrivals */
    function render(arrivals) {
        const list = get("list");
        const report = get("report");
        const active = state.scheduler.responsive;
        get("status").replaceChildren(el("span",active ? "Scheduler active" : "Scheduler delayed",
            active ? "success" : "failure"),el("small","Started " + time(state.started) + " · " + zone));
        get("instance").textContent = "Instance " + state.instance.slice(0,8);
        get("updated").textContent = section === "history" && pinned
            ? "Browsing older runs · Updated " + time(refreshedAt) + " · Refresh to restart"
            : "Updated " + time(state.now);
        get("updated").className = "";
        report.replaceChildren();
        const h = state.history;
        const groups = get("groups");
        groups.replaceChildren();
        const portal = params.get("portal");
        const names = new Set(state.portals.map(p => p.name));
        if (section === "history") for (const name of state.historyPortals) names.add(name);
        if (portal) names.add(portal);
        if (names.size) {
            const select = doc.createElement("select");
            select.ariaLabel = "Portal filter";
            select.add(new Option("All portals",""));
            for (const name of names) select.add(new Option(name,name));
            select.value = portal || "";
            select.onchange = () => {
                params.delete("jobId");
                update("portal",select.value);
                refresh();
            };
            groups.append(select);
            const relevant = state.portals.filter(p => !portal || p.name === portal);
            const failed = relevant.reduce((n,p) => n + p.failing,0);
            groups.append(el("small",relevant.reduce((n,p) => n + p.enabled,0) + " enabled · " +
                failed + " failing",failed ? "failure" : ""));
            for (const p of relevant) if (p.maintenance)
                groups.append(el("small",p.name + (p.maintenance.active ? " · Maintenance until " :
                    " · Maintenance starts ") + time(p.maintenance.active ? p.maintenance.ends : p.maintenance.starts)));
        }
        get("message").textContent = h.writeFailed || h.cleanupFailed || h.recovering || state.completeness.missing ?
            "Check history in Settings · " + h.pending + " queued · " + h.dropped + " dropped" : "";
        if (section === "dashboard") report.append(views.metrics(state),
            warmingPanel(doc,state.warming,showRuns),views.timeline(state));
        if (section !== "jobs") report.append(el("small",
            (params.has("from") ? time(state.from) + " – " + time(state.to) + " · " : "") +
            (state.totals.manual ?? 0) + " manual · " + (state.totals.scheduled ?? 0) + " scheduled · " +
            (state.completeness.limited ? "Coverage from " + time(state.coverage) + " · " : "") +
            (state.completeness.pending ? state.completeness.pending + " pending · " : "") +
            (state.completeness.delayed ? "Writer delayed · " : "") +
            (state.completeness.missing ? "Missing writes · " : "") +
            (state.oldest ? "Oldest record " + time(state.oldest) : "No retained records"),"coverage"));
        list.replaceChildren();
        if (section === "history") {
            const select = /** @type {HTMLSelectElement} */(root.querySelector("#filters select"));
            const choices = new Map(state.filters.map(j => [j.id,j.removed ? j.name + " (removed)" : j.name]));
            for (const job of state.jobs) choices.set(job.id,job.name);
            const id = params.get("jobId");
            if (id && !choices.has(id)) choices.set(id,id);
            select.length = 1;
            choices.forEach((name,id) => select.add(new Option(name,id)));
            select.value = params.get("jobId") || "";
            if (events.length) list.append(views.historyList(events));
            if (cursor) list.append(button("Load older runs",() => refresh(true)));
        } else {
            const jobs = filterJobs(state.jobs,params);
            if (jobs.length) list.append(views.catalogue(jobs,arrivals,state.warming));
        }
        if (!list.childElementCount) {
            const first = !readOnly && !state.jobs.length && section !== "history";
            const empty = el("div","","empty");
            empty.append(el("h2",first ? "No scheduled jobs" : section === "history" ?
                "No runs in this range" : "No matching jobs"),
                button(first ? "Add your first job" : "Clear filters",
                    () => first ? editor() : go(section),"link"));
            list.append(empty);
        }
        guide.loaded(section);
    }
    function exportButton() {
        return /** @type {HTMLButtonElement} */(get("export-runs"));
    }
    /** @param {boolean} [more] @param {boolean} [navigation] */
    async function refresh(more = false, navigation = false) {
        reading = true;
        const token = ++serial;
        const loading = setTimeout(() => {
            if (reading && token === serial && !closed) get("updated").textContent = "Loading history…";
        },1000);
        try {
            const query = summaryQuery();
            const browsing = section === "history";
            if (browsing) {
                exportButton().disabled = true;
                for (const k of ["jobId","outcome","trigger","code"])
                    if (params.get(k)) query.set(k,params.get(k));
                query.set("includeSummary","true");
            }
            const page = query.toString();
            if (more && cursor && state && page === loadedPage) {
                query.set("cursor",cursor);
                query.set("from",state.from);
                query.set("to",state.to);
            }
            const endpoint = browsing ? "runs" : section === "jobs" ? "catalogue" : "dashboard";
            const reuse = browsing && navigation && pinned && state && page === loadedPage;
            const result = reuse ? {summary:state,items:events,cursor} : await request(endpoint + "?" + query);
            /** @type {State} */
            const data = browsing ? result.summary : result;
            if (closed || token !== serial) return;
            if (state && data.instance !== state.instance) {
                dialog.close(); editing = false; events = []; loadedPage = undefined;
                get("list").replaceChildren(); get("report").replaceChildren();
                if (query.has("cursor")) { await refresh(); return; }
            }
            const arrivals = new Set(data.jobs.filter(j => state && j.marks.length &&
                state.jobs.find(old => old.id === j.id)?.marks[0]?.id !== j.marks[0].id)
                .map(j => j.marks[0].id));
            if (browsing) {
                /** @type {import("./runPages").Page} */
                const prior = page === loadedPage ? {items:events,cursor} : {items:[]};
                const floor = Math.max(Date.parse(data.history.cutoff),Date.parse(data.from));
                pinned = reuse || query.has("cursor");
                if (!pinned) refreshedAt = data.now;
                const combined = combineRuns(prior,result,query.has("cursor"),floor);
                events = combined.items;
                cursor = combined.cursor;
                loadedPage = page;
                const url = exportUrl(query,data);
                const csv = exportButton();
                csv.onclick = () => location.assign(url);
                csv.disabled = false;
            }
            state = data;
            lastRead = Date.now();
            const focus = /** @type {HTMLElement} */(doc.activeElement)?.dataset?.focus;
            render(arrivals);
            if (focus) /** @type {HTMLElement} */(root.querySelector('[data-focus="' + focus + '"]'))
                ?.focus({preventScroll:true});
            if (!editing && !pending && kind && selected) {
                if (!/^[\da-f-]{36}$/i.test(selected)) return expired();
                const id = encodeURIComponent(selected);
                const detail = await request(kind === "run" ? "runs/" + id :
                    "dashboard?" + detailQuery(id));
                if (closed || token !== serial || editing || pending) return;
                const scroll = dialog.scrollTop;
                const name = dialog.contains(doc.activeElement) ? doc.activeElement.textContent : null;
                if (kind === "run") { showDialog("run"); dialog.append(views.runDetail(detail)); }
                else details(detail);
                dialog.scrollTop = scroll;
                if (name) Array.from(dialog.querySelectorAll("button")).find(b =>
                    b.textContent === name)?.focus({preventScroll:true});
            }
        } catch (reason) {
            if (closed || token !== serial) return;
            if (reason.code === "missing") return expired();
            get("updated").textContent = "Stale · " + (state ? time(state.now) : "Retrying");
            get("updated").className = "failure";
        } finally { clearTimeout(loading); if (token === serial) reading = false; }
    }
    /** @param {string} id */
    function detailQuery(id) {
        const query = summaryQuery();
        query.delete("portal");
        query.set("jobId",id);
        query.set("comparable","true");
        return query;
    }
    function summaryQuery() {
        const query = new URLSearchParams({window:range});
        for (const k of ["from","to","portal"]) if (params.get(k)) query.set(k,params.get(k));
        return query;
    }
    function custom() {
        if (!state) return;
        editing = true;
        showDialog("range");
        dialog.append(el("h2","Custom range"),el("p","Local time · " + zone));
        /** @param {string} iso */
        function local(iso) {
            const d = new Date(iso);
            return new Date(+d - d.getTimezoneOffset()*60000).toISOString().slice(0,16);
        }
        /** @param {string} title @param {string} value */
        function instant(title,value) {
            const label = el("label",title);
            const input = doc.createElement("input");
            input.type = "datetime-local";
            input.required = true;
            input.min = local(state.history.cutoff);
            input.max = local(state.now);
            input.value = local(value) < input.min ? input.min : local(value);
            label.append(input);
            dialog.append(label);
            return input;
        }
        const start = instant("From",state.from), end = instant("Until",state.to);
        dialog.append(button("Apply range",() => {
            end.setCustomValidity(end.value <= start.value ? "Choose a later end time." : "");
            if (!start.reportValidity() || !end.reportValidity()) return;
            params.set("from",new Date(start.value).toISOString());
            params.set("to",new Date(end.value).toISOString());
            history.replaceState(null,"","#" + section + "?" + params);
            navigate();
        },"primary"));
    }
    get("settings").onclick = () => {
        if (!state) return;
        editing = true;
        showDialog("settings");
        const h = state.history;
        const label = el("label","Retention in days");
        label.dataset.help = "retention";
        const days = doc.createElement("input");
        days.type = "number"; days.min = "1"; days.max = "365"; days.required = true;
        days.value = String(h.days);
        label.append(days);
        const info = el("p","Cutoff · " + time(h.cutoff));
        const save = button("Review change",async () => {
            if (!days.reportValidity()) return;
            const value = Number(days.value);
            save.disabled = true;
            try {
                const preview = await request("settings/history?days=" + value);
                if (preview.expected !== h.days) throw new Error("Settings changed. Reopen this panel.");
                const prompt = "Keep " + value + " days for all portals. Cutoff " +
                    time(preview.cutoff) + ". About " + preview.count + " older run records will expire permanently. Schedule changes follow the same cutoff.";
                info.textContent = prompt;
                if (!confirm(prompt)) return;
                await request("settings/history","PUT",{days:value,expected:h.days,confirmed:true});
                dismiss();
            } catch (e) { info.textContent = e.message; }
            finally { save.disabled = false; }
        },"primary");
        dialog.append(el("h2","Settings"),publicationControl(doc,request),el("h3","History"),
            el("p","One window for all portals. Expired records cannot be restored."),label,info,save,
            el("h3","History status"),el("p",h.pending + " queued · " + Math.ceil(h.lagSeconds) + " s lag · " + h.dropped + " dropped in total · " +
                (h.writeFailed ? "Retrying writes" : h.recovering ? "Waiting for a fresh write" : "Writer active")),
            el("p","Last cleanup · " + (h.lastCleanup ? time(h.lastCleanup) : "Pending") +
                " · " + h.deleted + " deleted" + (h.cleanupFailed ? " · Cleanup failed" : "")));
        const s = state.scheduler;
        dialog.append(el("h3","Scheduler"),el("p",s.active + " active · " + s.overdue + " overdue · " +
            s.stalled + " stalled"),el("small","Recent 5 min · " + s.missed + " missed slots · " +
                s.peakDelayMs + " ms peak dispatch delay"));
        const changes = el("section","","change-log");
        const older = button("Show configuration changes",async () => {
            try {
                const page = await request("changes" + (older.dataset.before ? "?before=" + older.dataset.before : ""));
                for (const item of page.items) {
                    const name = state.jobs.find(j => j.id === item.jobId)?.name || item.jobId;
                    changes.append(el("small",time(item.changed) + " · " + item.actor),
                        el("div",item.action + " · " +
                            (item.detail || name + " · revision " + item.revision)));
                }
                older.hidden = !page.before;
                older.dataset.before = page.before;
                older.textContent = "Older changes";
                if (!page.items.length) changes.append(el("small","No retained schedule changes"));
            } catch (e) { changes.textContent = e.message; }
        });
        const alerts = el("section");
        alerts.dataset.help = "alerts";
        older.dataset.help = "audit";
        dialog.append(el("h3","Failure and recovery alerts"),alerts);
        request("settings/alerts").then(rule => {
            const status = el("p",rule.pending + " queued · " + rule.failed + " unconfirmed");
            const label = el("label","Consecutive failures");
            const threshold = doc.createElement("input");
            threshold.type = "number"; threshold.min = "1"; threshold.max = "100"; threshold.required = true;
            threshold.value = String(rule.threshold);
            label.append(threshold);
            const enabled = doc.createElement("input");
            enabled.type = "checkbox"; enabled.checked = rule.enabled;
            enabled.disabled = !rule.configured && !rule.enabled;
            const toggle = el("label","Notify on opening and recovery ");
            toggle.append(enabled);
            /** @param {string} title @param {boolean} checked */
            function cadence(title, checked) {
                const label = el("label",title);
                const input = doc.createElement("input");
                input.type = "checkbox"; input.checked = checked;
                input.disabled = !rule.configured && !checked;
                label.prepend(input);
                return {label,input};
            }
            const missed = cadence(" Notify after two consecutive missed slots",rule.missed);
            const daily = cadence(" Daily summary (UTC)",rule.daily);
            const weekly = cadence(" Weekly summary (Monday UTC)",rule.weekly);
            const apply = button("Save alerts",async () => {
                if (!threshold.reportValidity()) return;
                try {
                    await request("settings/alerts","PUT",{enabled:enabled.checked,threshold:Number(threshold.value),
                        daily:daily.input.checked,weekly:weekly.input.checked,missed:missed.input.checked});
                    dismiss();
                } catch (e) { status.textContent = e.message; }
            });
            alerts.className = "alert-rule";
            if (!rule.configured) alerts.append(el("small","Configure a webhook, Telegram or email in private host settings."));
            alerts.append(toggle,label,missed.label,daily.label,weekly.label,status,apply);
            if (rule.channels?.length) {
                const channel = doc.createElement("select");
                channel.ariaLabel = "Notification channel";
                channel.add(new Option("Select a channel",""));
                for (const name of rule.channels) channel.add(new Option(name.toUpperCase(),name));
                const result = el("p");
                result.role = "status";
                const send = button("Send test",async () => {
                    const target = channel.value;
                    if (!target || !confirm("Send one KeepWarm test to " + target.toUpperCase() + "?")) return;
                    send.disabled = channel.disabled = true;
                    result.textContent = "Sending…";
                    try {
                        const reply = await request("settings/notifications/test","POST",{channel:target,confirmed:true});
                        result.textContent = target.toUpperCase() + " · " + reply.outcome;
                    } catch { result.textContent = "Outcome unknown. Check Incidents before sending another test."; }
                    finally { send.disabled = channel.disabled = false; }
                });
                send.disabled = true;
                channel.onchange = () => { send.disabled = !channel.value; };
                const actions = el("div","","actions");
                actions.append(channel,send);
                alerts.after(el("h3","Test notification"),actions,result);
            }
        }).catch(() => alerts.append(el("p","Alert settings unavailable")));
        if (state.portals.length) {
            dialog.append(el("h3","Portal maintenance"),el("p","Scheduled slots are skipped. Manual runs remain available."));
            const portals = doc.createElement("select");
            portals.ariaLabel = "Maintenance portal";
            for (const p of state.portals) portals.add(new Option(p.name,p.name));
            if (state.portals.some(p => p.name === params.get("portal"))) portals.value = params.get("portal");
            const status = el("p");
            const duration = doc.createElement("input");
            duration.type = "number"; duration.min = "1"; duration.value = "30"; duration.required = true;
            const label = el("label","Minutes from now");
            label.append(duration);
            /** @param {boolean} start */
            async function change(start) {
                if (start && !duration.reportValidity()) return;
                const durationMinutes = start ? duration.valueAsNumber : null;
                if (!confirm((start ? "Start maintenance for " : "End maintenance for ") + portals.value + "?")) return;
                try {
                    await request("settings/maintenance","PUT",{portal:portals.value,durationMinutes});
                    dismiss();
                } catch (e) { status.textContent = e.message; }
            }
            const actions = el("div","","actions");
            actions.append(button("Start maintenance",() => change(true)),button("End maintenance",() => change(false)));
            function describe() {
                const w = state.portals.find(p => p.name === portals.value)?.maintenance;
                status.textContent = w ? time(w.starts) + " – " + time(w.ends) : "No maintenance scheduled";
            }
            portals.onchange = describe;
            describe();
            dialog.append(portals,status,label,actions);
        }
        dialog.append(el("h3","Change log"),changes,older);
    };
    get("refresh").onclick = () => refresh();
    if (!readOnly) get("add").onclick = () => editor();
    function visible() {
        if (doc.hidden || reading || (section === "history" && pinned && loadedPage)) return;
        const wide = state && Date.parse(state.to)-Date.parse(state.from) > dayMs;
        if (!wide || kind || Date.now()-lastRead >= longReportRefreshMs) refresh();
    }
    const timer = setInterval(visible,5000);
    doc.addEventListener("visibilitychange", visible);
    window.addEventListener("popstate",navigate);
    navigate();
    return () => {
        closed = true;
        guide.dispose();
        dialog.close();
        clearInterval(timer);
        doc.removeEventListener("visibilitychange",visible);
        window.removeEventListener("popstate",navigate);
    };
}
