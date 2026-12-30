import { elements } from "./ui.js";

/** @param {Document} doc @param {import("./types").Request} request */
export function publicationControl(doc,request) {
    const {el} = elements(doc);
    const panel = el("section","","publication");
    const toggle = doc.createElement("input");
    toggle.type = "checkbox";
    toggle.disabled = true;
    const label = el("label","Publish dashboard");
    label.prepend(toggle);
    const link = doc.createElement("a");
    link.href = "/public";
    link.textContent = "Open public dashboard ↗";
    link.target = "_blank";
    link.rel = "noopener";
    link.hidden = true;
    const row = el("div","","switch-row");
    row.append(label,link);
    const message = el("p","Checking publication status…");
    message.setAttribute("role","status");
    panel.append(el("h3","Public access"),row,message);

    /** @param {{published:boolean}} state */
    function render(state) {
        toggle.disabled = false;
        toggle.checked = state.published;
        link.hidden = !state.published;
        message.textContent = state.published ?
            "Anyone with the link can see all job and portal names, status, uptime and charts." :
            "Off. The dashboard requires sign-in.";
    }

    async function read() {
        try {
            render(await request("settings/dashboard"));
        } catch {
            toggle.disabled = true;
            link.hidden = true;
            message.textContent = "Could not verify access. Reopen Settings to check.";
        }
    }

    toggle.onchange = async () => {
        if (toggle.checked && !confirm("Publish all job and portal names, status, uptime and charts? " +
            "Anyone can view them without signing in. Check that the names contain no private information.")) {
            toggle.checked = false;
            return;
        }
        toggle.disabled = true;
        try {
            render(await request("settings/dashboard","PUT",{published:toggle.checked}));
        } catch {
            await read();
            if (!toggle.disabled) message.textContent = "Could not confirm the change. " + message.textContent;
        }
    };
    void read();
    return panel;
}
