/** @typedef {import("./types").EventRow} Run */
/** @param {Document} doc */
export function elements(doc) {
    /** @param {string} tag @param {string} [value] @param {string} [style] */
    function el(tag, value = "", style = "") {
        const node = doc.createElement(tag);
        node.className = style;
        node.textContent = value;
        return node;
    }
    /** @param {string} label @param {()=>unknown} click @param {string} [style] */
    function button(label, click, style = "") {
        const node = doc.createElement("button");
        node.type = "button";
        node.className = style;
        node.textContent = label;
        node.onclick = click;
        return node;
    }
    /** @param {Run} run */
    function badge(run) {
        if (!run) return el("span","Never run","muted");
        /** @type {Record<string,string>} */
        const names = { failure:"× Failed", success:run.recovery ? "✓ Recovered" : "✓ Success",
            running:"Running", skipped:"– Skipped", cancelled:"Cancelled" };
        return el("span",names[run.outcome] + (run.code ? " " + run.code : ""),
            "badge " + run.outcome);
    }
    /** @param {HTMLElement} box @param {string} name @param {string|number} value */
    function field(box, name, value) {
        box.append(el("dt",name),el("dd",String(value ?? "—")));
    }
    /** @param {string} id @param {string} topic @param {string} explanation */
    function hint(id,topic,explanation) {
        const box = el("span","","hint");
        const tip = el("span",explanation);
        tip.id = id;
        tip.role = "tooltip";
        tip.hidden = true;
        const show = () => { tip.hidden = false; };
        const hide = () => { tip.hidden = true; };
        const trigger = button("?",show);
        trigger.ariaLabel = "About " + topic;
        trigger.setAttribute("aria-describedby",id);
        trigger.onfocus = show;
        trigger.onblur = hide;
        trigger.onkeydown = event => { if (event.key === "Escape") hide(); };
        box.onmouseenter = show;
        box.onmouseleave = hide;
        box.append(trigger,tip);
        return box;
    }
    return {el,button,badge,field,hint};
}
