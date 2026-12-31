import { combineRuns, exportUrl } from "./runPages.js";
import { refreshFeedback } from "./refreshFeedback.js";
import { manage } from "./manage.js";
import { showSettings } from "./settings.js";
import { createGuide } from "./guide.js";
import { elements } from "./ui.js";
import { edit } from "./editor.js";
import { capacity } from "./capacity.js";
import { incidents } from "./incidents.js";
import { riskPanel } from "./risks.js";
import { warmingPanel } from "./warming.js";
import { createViews } from "./views.js";
import { filterJobs, interval, time } from "./format.js";

/** @typedef {import("./types").State} State */
/** @typedef {import("./types").Job} Job */
/** @typedef {import("./types").EventRow} Run */

/** @param {Document} doc @param {Element} root @param {import("./types").Request} request
 * @param {{version:string,readOnly:boolean,loginName:string}} session @param {()=>Promise<void>} logout */
export function mount(doc, root, request, session, logout) {
    const {version, readOnly, loginName} = session;
    const {button,el} = elements(doc);
    root.innerHTML = `<aside>
      <div class="brand"><img src="/coil.svg" width="44" height="44" alt="">KeepWarm</div>
      <nav>
        <a href="#dashboard"><svg viewBox="0 0 20 20"><path d="M2 2h6v7H2zM12 2h6v4h-6zM2 13h6v5H2zM12 10h6v8h-6z"/></svg>Dashboard</a>
        <a href="#jobs"><svg viewBox="0 0 20 20"><path d="M2 4h2m4 0h10M2 10h2m4 0h10M2 16h2m4 0h10"/></svg>Jobs</a>
        <a href="#history"><svg viewBox="0 0 20 20"><path d="M2 3v5h5M2 8a8 8 0 1 1 1 7M10 5v6l4 2"/></svg>Run history</a>
      </nav>
      <footer><b id="instance"></b><small id="release"></small>
        <div class="account">Signed in as <bdi id="login-name"></bdi></div>
        <button id="logout">Sign out</button></footer>
    </aside>
    <main id="workspace">
      <header><div><h1></h1><div id="status"></div></div>
        <div class="actions"><button id="settings">Settings</button>
          <button id="refresh" aria-label="Refresh" title="Refresh" aria-describedby="updated">
            <svg viewBox="0 0 24 24" aria-hidden="true">
              <path class="arrow" d="M20 5v6h-6 M20 11a8 8 0 1 0-1.6 6"/>
              <path class="check" d="m4 12 5 5L20 6"/>
              <path class="error" d="M12 5v9 M12 19h.01"/>
            </svg>
          </button>
          <button class="primary" id="add">+ Add job</button></div></header>
      <div class="line tools"><small id="updated" role="status"></small><div id="windows"></div></div>
      <p role="alert" id="message"></p><div id="report"></div>
      <div id="groups" hidden>
        <select aria-label="Portal filter"><option value="">All portals</option></select>
        <div id="portal-info"></div>
      </div>
      <div id="filters"></div><div id="list"></div>
    </main>
    <dialog aria-label="Details"></dialog>`;
    /** @param {string} id */
    const get = id => doc.getElementById(id);
    const dialog = root.querySelector("dialog");
    const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    const windows = get("windows");
    const feedback = refreshFeedback(get("refresh"),get("updated"));
    const portalFilter = /** @type {HTMLSelectElement} */(root.querySelector("#groups select"));
    portalFilter.onchange = () => {
        params.delete("jobId");
        update("portal",portalFilter.value);
        refresh();
    };
    get("release").textContent = "KeepWarm v" + version;
    get("login-name").textContent = loginName;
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
        refresh("navigation");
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
        const customRange = button("Custom",custom,params.has("from") ? "chosen" : "");
        customRange.id = "custom-range";
        windows.append(customRange);
        const bar = get("filters");
        const fields = el("div","","filter-fields");
        const actions = el("div","","filter-actions");
        bar.replaceChildren(fields,actions);
        /** @param {string} key @param {string} label @param {string[]} values */
        function select(key,label,values) {
            const node = doc.createElement("select");
            node.name = key;
            node.ariaLabel = label;
            node.add(new Option(label,""));
            for (const value of values) node.add(new Option(value,value));
            node.value = params.get(key) || "";
            node.onchange = () => update(key,node.value);
            fields.append(node);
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
            code.inputMode = "numeric";
            fields.append(code);
            if (params.get("from")) fields.append(button(time(params.get("from")) + " – " +
                time(params.get("to")) + " ×",() => {
                    params.delete("from"); update("to",""); controls();
                }));
        } else {
            const search = doc.createElement("input");
            search.type = "search";
            search.placeholder = search.ariaLabel = "Search jobs";
            search.value = params.get("q") || "";
            search.oninput = () => update("q",search.value);
            fields.append(search);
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
            actions.append(csv);
        } else {
            const report = button("Portal report",portalReport,"link");
            report.id = "portal-report";
            actions.append(report);
        }
        const timeline = button("Incidents",() => {
            editing = true;
            showDialog("incidents");
            const query = summaryQuery();
            if (section === "history" && params.get("jobId")) query.set("jobId",params.get("jobId"));
            const box = el("div","","incidents");
            dialog.append(box);
            incidents(doc,box,request,query,open).then(guide.sync);
        },"link");
        timeline.id = "incidents";
        actions.append(timeline);
        actions.append(button("Clear filters",() => go(section),"link"));
        if (section === "jobs" && !readOnly) {
            const bulk = button("Manage jobs",() => {
                if (!state || pending) return;
                editing = true;
                showDialog("manage");
                manage(doc,dialog,filterJobs(state.jobs,params),command,request,value => pending = value);
            });
            bulk.id = "manage-jobs";
            actions.append(bulk);
        }
        syncAvailability();
    }
    function syncAvailability() {
        for (const action of root.querySelectorAll("#manage-jobs,#settings,#custom-range"))
            action.toggleAttribute("disabled",!state);
    }
    // Keep an open native picker intact when a background refresh returns the same options.
    /** @param {HTMLSelectElement} select @param {Map<string,string>} choices @param {string} value */
    function syncChoices(select,choices,value) {
        const same = select.length === choices.size + 1 && Array.from(choices).every(([id,label],i) =>
            select.options[i+1].value === id && select.options[i+1].textContent === label);
        if (!same) {
            select.length = 1;
            choices.forEach((name,id) => select.add(new Option(name,id)));
        }
        if (select.value !== value) select.value = value;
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
        const gapsOpen = !!report.querySelector(".monitoring details[open]");
        report.replaceChildren();
        const h = state.history;
        const info = get("portal-info");
        info.replaceChildren();
        const portal = params.get("portal");
        const names = new Set(state.portals.map(p => p.name));
        if (section === "history") for (const name of state.historyPortals) names.add(name);
        if (portal) names.add(portal);
        get("groups").hidden = !names.size;
        if (names.size) {
            syncChoices(portalFilter,new Map(Array.from(names,name => [name,name])),portal || "");
            const relevant = state.portals.filter(p => !portal || p.name === portal);
            const failed = relevant.reduce((n,p) => n + p.failing,0);
            info.append(el("small",relevant.reduce((n,p) => n + p.enabled,0) + " enabled · " +
                failed + " failing",failed ? "failure" : ""));
            for (const p of relevant) if (p.maintenance)
                info.append(el("small",p.name + (p.maintenance.active ? " · Maintenance until " :
                    " · Maintenance starts ") + time(p.maintenance.active ? p.maintenance.ends : p.maintenance.starts)));
        }
        get("message").textContent = h.writeFailed || h.cleanupFailed || h.recovering || state.completeness.missing ?
            "Check history in Settings · " + h.pending + " queued · " + h.dropped + " dropped" : "";
        if (section === "dashboard") report.append(views.metrics(state),
            warmingPanel(doc,state.warming,showRuns),riskPanel(doc,state.warming,open),views.timeline(state));
        if (section !== "jobs") {
            const tracking = state.completeness.monitoring;
            if (tracking) report.append(views.monitoring(tracking,gapsOpen));
            else report.append(el("small","Monitoring coverage unavailable for this period.","coverage"));
        }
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
            syncChoices(select,choices,id || "");
            if (events.length) list.append(views.historyList(events));
            if (cursor) list.append(button("Load older runs",() => refresh("older")));
        } else {
            const jobs = filterJobs(state.jobs,params);
            if (jobs.length) list.append(views.catalogue(jobs,arrivals,state.warming));
        }
        if (!list.childElementCount) {
            const empty = el("div","","empty");
            const history = section === "history";
            const filtered = ["portal","jobId","trigger","outcome","code","method","enabled","q"]
                .some(key => params.get(key));
            if (!history && !filtered && !state.jobs.length) {
                empty.append(el("h2","No scheduled jobs"),el("p",readOnly ?
                    "Jobs will appear here when an administrator adds them." :
                    "Add an endpoint and choose how often KeepWarm should check it."));
                if (!readOnly) empty.append(button("Add your first job",() => editor(),"link"));
            } else if (filtered) {
                empty.append(el("h2",history ? "No matching runs" : "No matching jobs"),
                    el("p","Try a different filter or clear your selection."),
                    button("Clear filters",() => go(section),"link"));
            } else {
                empty.append(el("h2","No runs in this range"),el("p",
                    "Choose a wider time range or wait for the next check."));
                if (range !== "7d" || params.has("from"))
                    empty.append(button("Show last 7 days",() => go("history",{window:"7d"}),"link"));
            }
            list.append(empty);
        }
        syncAvailability();
        guide.loaded(section);
    }
    function exportButton() {
        return /** @type {HTMLButtonElement} */(get("export-runs"));
    }
    /** @param {"manual"|"navigation"|"older"|"poll"|"update"} [source] */
    async function refresh(source = "update") {
        const manual = source === "manual";
        if (manual && feedback.busy()) return;
        reading = true;
        const token = ++serial;
        if (source !== "poll") feedback.start(manual);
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
            if (source === "older" && cursor && state && page === loadedPage) {
                query.set("cursor",cursor);
                query.set("from",state.from);
                query.set("to",state.to);
            }
            const endpoint = browsing ? "runs" : section === "jobs" ? "catalogue" : "dashboard";
            const reuse = browsing && source === "navigation" && pinned && state && page === loadedPage;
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
            feedback.updated(browsing && pinned
                ? "Browsing older runs · Updated " + time(refreshedAt) + " · Refresh to restart"
                : "Updated " + time(state.now), manual);
            if (focus) /** @type {HTMLElement} */(root.querySelector('[data-focus="' + focus + '"]'))
                ?.focus({preventScroll:true});
            if (!editing && !pending && kind && selected) {
                if (!/^[\da-f-]{36}$/i.test(selected)) return expired();
                const id = encodeURIComponent(selected);
                const detail = await request(kind === "run" ? "runs/" + id :
                    "dashboard?" + detailQuery(id));
                if (closed || token !== serial || editing || pending) return;
                const sameView = dialog.open && dialog.dataset.guide === kind;
                const scroll = sameView ? dialog.scrollTop : 0;
                const name = sameView && dialog.contains(doc.activeElement) ? doc.activeElement.textContent : null;
                if (kind === "run") { showDialog("run"); dialog.append(views.runDetail(detail)); }
                else details(detail);
                dialog.scrollTop = scroll;
                if (name) Array.from(dialog.querySelectorAll("button")).find(b =>
                    b.textContent === name)?.focus({preventScroll:true});
            }
        } catch (reason) {
            if (closed || token !== serial) return;
            if (reason.code === "missing" && kind && selected) {
                feedback.reset();
                return expired();
            }
            feedback.failed(state ? time(state.now) : "");
        } finally { if (token === serial) reading = false; }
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
        showSettings(doc,dialog,request,dismiss,state,params);
    };
    get("refresh").onclick = () => refresh("manual");
    if (!readOnly) get("add").onclick = () => editor();
    function visible() {
        if (doc.hidden || reading || (section === "history" && pinned && loadedPage)) return;
        const wide = state && Date.parse(state.to)-Date.parse(state.from) > dayMs;
        if (!wide || kind || Date.now()-lastRead >= longReportRefreshMs) refresh("poll");
    }
    const timer = setInterval(visible,5000);
    doc.addEventListener("visibilitychange", visible);
    window.addEventListener("popstate",navigate);
    navigate();
    return () => {
        closed = true;
        feedback.reset();
        guide.dispose();
        dialog.close();
        clearInterval(timer);
        doc.removeEventListener("visibilitychange",visible);
        window.removeEventListener("popstate",navigate);
    };
}
