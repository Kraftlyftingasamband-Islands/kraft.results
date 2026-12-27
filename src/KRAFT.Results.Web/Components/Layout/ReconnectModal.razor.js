// Set up event handlers
const reconnectModal = document.getElementById("components-reconnect-modal");
reconnectModal.addEventListener("components-reconnect-state-changed", handleReconnectStateChanged);

const retryButton = document.getElementById("components-reconnect-button");
retryButton.addEventListener("click", retry);

const resumeButton = document.getElementById("components-resume-button");
resumeButton.addEventListener("click", resume);

// A page marked data-reconnect="auto", such as the operator screen, shows its own notice instead of the dialog and
// keeps trying until it is back, reloading once the server is reached but has forgotten the session.
const firstAutoRetryDelay = 1000;
const longestAutoRetryDelay = 10000;
let autoRetryDelay = firstAutoRetryDelay;
let autoRetryTimer = null;

function autoReconnectPage() {
    return document.querySelector("[data-reconnect='auto']");
}

function handleReconnectStateChanged(event) {
    const page = autoReconnectPage();
    if (page) {
        handleAutoReconnectState(page, event.detail.state);
        return;
    }

    if (event.detail.state === "show") {
        reconnectModal.showModal();
    } else if (event.detail.state === "hide") {
        reconnectModal.close();
    } else if (event.detail.state === "failed") {
        document.addEventListener("visibilitychange", retryWhenDocumentBecomesVisible);
    } else if (event.detail.state === "rejected") {
        location.reload();
    }
}

function handleAutoReconnectState(page, state) {
    if (state === "hide") {
        page.removeAttribute("data-circuit-off");
        clearTimeout(autoRetryTimer);
        autoRetryTimer = null;
        autoRetryDelay = firstAutoRetryDelay;
    } else if (state === "rejected") {
        location.reload();
    } else if (state === "paused") {
        page.setAttribute("data-circuit-off", "");
        resume();
    } else {
        page.setAttribute("data-circuit-off", "");
        if (state === "failed" || state === "resume-failed") {
            scheduleAutoRetry();
        }
    }
}

function scheduleAutoRetry() {
    if (autoRetryTimer !== null) {
        return;
    }

    // Spread out so screens do not all reconnect at once after a deploy.
    const delay = autoRetryDelay * (0.8 + Math.random() * 0.4);
    autoRetryTimer = setTimeout(async () => {
        autoRetryTimer = null;
        autoRetryDelay = Math.min(autoRetryDelay * 2, longestAutoRetryDelay);
        try {
            const successful = await Blazor.reconnect();
            if (!successful) {
                const resumed = await Blazor.resumeCircuit();
                if (!resumed) {
                    location.reload();
                }
            }
        } catch {
            scheduleAutoRetry();
        }
    }, delay);
}

async function retry() {
    document.removeEventListener("visibilitychange", retryWhenDocumentBecomesVisible);

    try {
        // Reconnect will asynchronously return:
        // - true to mean success
        // - false to mean we reached the server, but it rejected the connection (e.g., unknown circuit ID)
        // - exception to mean we didn't reach the server (this can be sync or async)
        const successful = await Blazor.reconnect();
        if (!successful) {
            // We have been able to reach the server, but the circuit is no longer available.
            // We'll reload the page so the user can continue using the app as quickly as possible.
            const resumeSuccessful = await Blazor.resumeCircuit();
            if (!resumeSuccessful) {
                location.reload();
            } else {
                reconnectModal.close();
            }
        }
    } catch (err) {
        // We got an exception, server is currently unavailable
        document.addEventListener("visibilitychange", retryWhenDocumentBecomesVisible);
    }
}

async function resume() {
    try {
        const successful = await Blazor.resumeCircuit();
        if (!successful) {
            location.reload();
        }
    } catch {
        location.reload();
    }
}

async function retryWhenDocumentBecomesVisible() {
    if (document.visibilityState === "visible") {
        await retry();
    }
}
