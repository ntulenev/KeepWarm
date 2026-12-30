import { topics } from "./topics.js";

const seenKey = "keepwarm.pip.seen";

/** @param {Window} win */
export function firstVisit(win) {
    try {
        if (win.localStorage.getItem(seenKey) !== null) return false;
        win.localStorage.setItem(seenKey,"1");
        return true;
    } catch {
        return false;
    }
}

/** @param {Document} doc @param {Element} root @param {HTMLDialogElement} dialog
 * @param {boolean} readOnly @param {(route:string)=>void} navigate @param {()=>void} tryExample */
export function createGuide(doc,root,dialog,readOnly,navigate,tryExample) {
    const win = doc.defaultView;
    const host = doc.createElement("div");
    host.id = "pip";
    host.hidden = true;
    host.innerHTML = `
      <button type="button" class="pip-open" aria-label="Open Pip’s guide" aria-controls="pip-panel">
        <span class="pip-hint" role="tooltip">Need a hand? Explore this page with Pip.</span>
        <span class="pip-badge" aria-hidden="true">?</span>
      </button>
      <section id="pip-panel" role="complementary" aria-label="Pip’s guide" hidden>
        <div class="pip-top">
          <div class="pip-title"><strong>Pip’s guide</strong><small></small></div>
          <button type="button" class="pip-close" aria-label="Close guide">×</button>
        </div>
        <select aria-label="Guide topic"></select>
        <p aria-live="polite"></p>
        <button type="button" class="pip-example">Try GitHub Status</button>
        <div class="pip-controls">
          <small></small>
          <button type="button" class="pip-back">Back</button>
          <button type="button" class="pip-next primary">Next</button>
        </div>
      </section>`;
    const art = doc.createElement("img");
    art.alt = "";
    art.src = "/pip.png";
    art.draggable = false;
    const launcher = host.querySelector("button");
    const panel = host.querySelector("section");
    const head = panel.querySelector(".pip-top");
    const pick = panel.querySelector("select");
    const text = panel.querySelector("p");
    const label = panel.querySelector(".pip-title small");
    const position = panel.querySelector(".pip-controls small");
    const [exit,example,back,next] = Array.from(panel.querySelectorAll("button"));
    if (readOnly) example.remove();
    const names = new Map(Object.entries({
        dashboard:"Dashboard",jobs:"Jobs",history:"Run history",editor:"Job editor",job:"Job details",
        run:"Run details",settings:"Settings",manage:"Manage jobs",report:"Portal report",range:"Custom range",
        incidents:"Incidents and deliveries",missing:"Details unavailable"
    }));
    const pages = ["dashboard","jobs","history"];
    /** @type {Array<import("./topics").Step & {page:string}>} */
    let steps = [];
    /** @type {HTMLElement} */
    let target;
    let active = "", section = "", index = 0, ready = false, disposed = false;
    const observer = new ResizeObserver(space);
    observer.observe(host);

    function space() {
        const height = host.offsetHeight + 36 + "px";
        doc.documentElement.style.setProperty("--pip-space",height);
    }

    /** @param {boolean} scroll */
    function highlight(scroll) {
        target?.classList.remove("pip-target");
        if (panel.hidden || !steps[index]) return;
        const scope = dialog.open ? dialog : root;
        target = scope.querySelector(steps[index].target);
        if (!target) return;
        const group = /** @type {HTMLDetailsElement} */ (target.closest(".setting-group"));
        if (group && scroll) group.open = true;
        target.classList.add("pip-target");
        if (target.matches(".editor details") && scroll) {
            /** @type {HTMLDetailsElement} */ (target).open = true;
        }
        if (scroll) {
            space();
            target.scrollIntoView({block:"nearest",inline:"nearest"});
        }
    }

    function show() {
        const step = steps[index];
        launcher.hidden = true;
        panel.hidden = false;
        head.prepend(art);
        label.textContent = names.get(step.page);
        pick.selectedIndex = index;
        text.textContent = step.text;
        position.textContent = index+1 + " of " + steps.length;
        back.disabled = index === 0;
        next.textContent = index === steps.length-1 ? "Done" : "Next";
        example.hidden = !step.sample;
        highlight(true);
    }

    /** @param {boolean} [focus] */
    function hide(focus = true) {
        panel.hidden = true;
        launcher.hidden = false;
        launcher.prepend(art);
        highlight(false);
        if (focus) launcher.focus({preventScroll:true});
    }

    /** @param {number} value */
    function choose(value) {
        if (value >= steps.length) return hide();
        if (value < 0) return;
        index = value;
        const page = steps[index].page;
        if (page !== active) navigate(page);
        else show();
    }

    /** @param {string} page */
    function populate(page) {
        const groups = new Map(Object.entries(topics(readOnly,dialog.dataset.example === "true")));
        steps = [];
        pick.replaceChildren();
        for (const route of dialog.open ? [page] : pages) {
            const group = doc.createElement("optgroup");
            group.label = names.get(route);
            for (const step of groups.get(route)) {
                group.append(new Option(step.label,String(steps.length)));
                steps.push({...step,page:route});
            }
            pick.append(group);
        }
    }

    // Only the active dialog can receive input while it is modal.
    function sync() {
        if (disposed || !ready) return;
        const page = dialog.open ? dialog.dataset.guide : section;
        const parent = dialog.open ? dialog : root;
        if (host.parentElement !== parent) parent.append(host);
        if (page === active) {
            highlight(false);
            return;
        }
        active = page;
        if (steps[index]?.page !== page || dialog.open) {
            populate(page);
            index = steps.findIndex(step => step.page === page);
        }
        if (!panel.hidden) show();
    }

    /** @param {string} page */
    function loaded(page) {
        section = page;
        if (!ready) {
            ready = true;
            host.hidden = false;
            hide(false);
            sync();
            if (firstVisit(win)) show();
        } else sync();
    }

    /** @param {KeyboardEvent} event */
    function escape(event) {
        if (event.key !== "Escape" || panel.hidden || event.defaultPrevented) return;
        if (dialog.open && !host.contains(doc.activeElement)) return;
        event.preventDefault();
        hide();
    }
    launcher.onclick = () => { show(); pick.focus({preventScroll:true}); };
    exit.onclick = () => hide();
    if (!readOnly) example.onclick = tryExample;
    pick.onchange = () => choose(pick.selectedIndex);
    back.onclick = () => choose(index-1);
    next.onclick = () => choose(index+1);
    dialog.addEventListener("close",sync);
    doc.addEventListener("keydown",escape);
    function dispose() {
        disposed = true;
        observer.disconnect();
        dialog.removeEventListener("close",sync);
        doc.removeEventListener("keydown",escape);
        doc.documentElement.style.removeProperty("--pip-space");
        target?.classList.remove("pip-target");
        host.remove();
    }
    return {loaded,sync,dispose};
}
