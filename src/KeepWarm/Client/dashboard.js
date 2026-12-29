/**
 * @param {Document} doc
 * @param {Element} root
 * @param {(path:string,method?:string,data?:unknown,headers?:Record<string,string>)=>Promise<any>} request
 * @param {string} version
 * @param {()=>Promise<void>} logout
 */
export function mount(doc, root, request, version, logout) {
    root.innerHTML = `<h1>Dashboard</h1><small></small> <button>Sign out</button>
        <form><label>Name<input name="name" required></label>
        <label>Description<input name="description" required></label>
        <label>GET<input name="url" type="url" required></label>
        <label>Seconds<input name="intervalSeconds" type="number" min="10" value="300"></label>
        <button>Save paused</button></form>
        <p role="alert"></p><section></section><pre></pre>`;
    root.querySelector("small").textContent = "v" + version;
    root.querySelector("button").onclick = logout;
    const form = root.querySelector("form");
    form.onsubmit = async event => {
        event.preventDefault();
        const fields = Object.fromEntries(new FormData(form));
        try {
            await request("jobs", "POST", { ...fields, method:"GET",
                intervalSeconds:Number(fields.intervalSeconds), timeoutSeconds:10, enabled:false });
            form.reset();
            await refresh();
        } catch (reason) { root.querySelector("p").textContent = reason.message; }
    };
    async function refresh() {
        const {jobs} = await request("dashboard");
        const list = root.querySelector("section");
        list.textContent = jobs.length ? "" : "Add your first job";
        for (const job of jobs) {
            const row = doc.createElement("p");
            row.textContent = job.name + " " + job.url + " ";
            if (!job.enabled) {
                const enable = doc.createElement("button");
                enable.textContent = "Resume";
                enable.onclick = async () => {
                    await request("jobs/" + job.id + "/resume", "POST", undefined,
                        { "If-Match":'"' + job.revision + '"' });
                    await refresh();
                };
                row.append(enable);
            }
            if (job.latest) {
                const result = doc.createElement("button");
                result.textContent = job.latest.outcome;
                result.onclick = async () => {
                    root.querySelector("pre").textContent = JSON.stringify(
                        await request("runs/" + job.latest.id), null, 2);
                };
                row.append(result);
            }
            list.append(row);
        }
    }
    refresh();
    const timer = setInterval(refresh, 5000);
    return () => clearInterval(timer);
}
