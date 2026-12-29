/** @param {Document} doc @param {typeof fetch} send */
export function createPage(doc, send) {
    const form = /** @type {HTMLFormElement} */ (doc.querySelector("#login"));
    const password = /** @type {HTMLInputElement} */ (doc.querySelector("#password"));
    const error = doc.querySelector("#error");
    const shell = doc.querySelector("#console");
    const reveal = doc.querySelector("#reveal");
    let csrf = "";
    /** @param {string} path @param {string} [method] @param {unknown} [data] @param {Record<string,string>} [extra] */
    async function request(path, method = "GET", data, extra = {}) {
        const response = await send("/api/" + path, { method,
            headers: { "Content-Type":"application/json", "X-CSRF":csrf, ...extra },
            body: JSON.stringify(data) });
        if (response.status === 401 && path !== "session") await bootstrap();
        const body = response.status === 204 ? null : await response.json();
        if (!response.ok) throw Object.assign(new Error(body.title), body);
        return body;
    }
    async function bootstrap() {
        shell.replaceChildren();
        const state = await request("session");
        csrf = state.csrf;
        doc.querySelector("#version").textContent = "v" + state.version;
        doc.getElementById("access").hidden = state.signedIn;
        doc.getElementById("console").hidden = !state.signedIn;
        if (state.signedIn) {
            await request("dashboard");
            shell.textContent = "Dashboard · No jobs yet · v" + state.version;
            const button = doc.createElement("button");
            button.textContent = "Sign out";
            button.onclick = async () => { await request("session","DELETE"); await bootstrap(); };
            shell.append(button);
        }
    }
    reveal.addEventListener("click", () => {
        password.type = password.type === "password" ? "text" : "password";
        reveal.textContent = password.type === "password" ? "Show" : "Hide";
    });
    form.onsubmit = async event => {
        event.preventDefault();
        error.textContent = "";
        try {
            await request("session","POST", {
                loginName:new FormData(form).get("login"), password:password.value
            });
            form.reset();
            await bootstrap();
        } catch (reason) { error.textContent = reason.message; }
    };
    bootstrap().catch(() => { error.textContent = "Unable to connect. Reload to try again."; });
}
