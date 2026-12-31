// Keep even a fast refresh visible without delaying the data or locking out another request.
const minimumSpinMs = 480;
const confirmationMs = 1500;
const slowReadMs = 1000;

/** @param {HTMLElement} button @param {HTMLElement} status */
export function refreshFeedback(button,status) {
    let started = 0, timer = 0;

    function busy() {
        return button.ariaBusy === "true";
    }

    function ready() {
        button.removeAttribute("aria-busy");
        button.removeAttribute("aria-disabled");
        button.title = "Refresh";
    }

    function reset() {
        clearTimeout(timer);
        ready();
        delete button.dataset.state;
        status.className = "";
    }

    /** @param {boolean} manual */
    function start(manual) {
        const interrupted = busy();
        reset();
        status.ariaLive = "polite";
        if (!manual) {
            if (interrupted) status.textContent = "Loading…";
            timer = window.setTimeout(() => { status.textContent = "Loading…"; },slowReadMs);
            return;
        }
        started = performance.now();
        button.dataset.state = "loading";
        button.ariaBusy = "true";
        button.ariaDisabled = "true";
        button.title = "Refreshing…";
        status.textContent = button.title;
    }

    function confirmRefresh() {
        button.dataset.state = "success";
        timer = window.setTimeout(reset,confirmationMs);
    }

    /** @param {string} timestamp @param {boolean} manual */
    function updated(timestamp,manual) {
        // Keep routine timestamp changes out of screen reader announcements.
        status.ariaLive = manual || button.dataset.state === "failure" ? "polite" : "off";
        status.textContent = timestamp;
        if (!manual) {
            // A background poll can finish while the previous check mark is still visible.
            if (!button.dataset.state || button.dataset.state === "failure") reset();
            return;
        }
        ready();
        status.className = "success";
        const remaining = minimumSpinMs - (performance.now() - started);
        if (remaining > 0) timer = window.setTimeout(confirmRefresh,remaining);
        else confirmRefresh();
    }

    /** @param {string} lastUpdate */
    function failed(lastUpdate) {
        reset();
        button.dataset.state = "failure";
        button.title = "Refresh failed. Try again";
        status.className = "failure";
        status.ariaLive = "polite";
        status.textContent = (lastUpdate ? "Stale · " + lastUpdate + " · " : "") + button.title;
    }

    return {start,updated,failed,busy,reset};
}
