// Set up event handlers
const reconnectModal = document.getElementById("components-reconnect-modal");
reconnectModal.addEventListener("components-reconnect-state-changed", handleReconnectStateChanged);

const retryButton = document.getElementById("components-reconnect-button");
retryButton.addEventListener("click", attemptReconnect);

const resumeButton = document.getElementById("components-resume-button");
resumeButton.addEventListener("click", resume);

// Once Blazor has given up, every page keeps trying until it is back, reloading once the server is reached but has
// forgotten the session. A page marked data-reconnect="auto", such as the operator screen, shows its own notice
// instead of the dialog.
const firstAttemptDelay = 1000;
const longestAttemptDelay = 10000;
let attemptDelay = firstAttemptDelay;
let attemptTimer = null;
let attemptRunning = false;

function autoReconnectPage() {
    return document.querySelector("[data-reconnect='auto']");
}

function handleReconnectStateChanged(event) {
    const state = event.detail.state;
    if (state === "hide") {
        endAttempts();
    }

    const page = autoReconnectPage();
    if (page) {
        handleAutoReconnectState(page, state);
        return;
    }

    if (state === "show") {
        reconnectModal.showModal();
    } else if (state === "hide") {
        reconnectModal.close();
    } else if (state === "failed") {
        document.addEventListener("visibilitychange", attemptWhenDocumentBecomesVisible);
        scheduleAttempt();
    } else if (state === "rejected") {
        location.reload();
    }
}

function handleAutoReconnectState(page, state) {
    if (state === "hide") {
        page.removeAttribute("data-circuit-off");
    } else if (state === "rejected") {
        location.reload();
    } else if (state === "paused") {
        page.setAttribute("data-circuit-off", "");
        resume();
    } else {
        page.setAttribute("data-circuit-off", "");
        if (state === "failed" || state === "resume-failed") {
            scheduleAttempt();
        }
    }
}

function scheduleAttempt() {
    if (attemptTimer !== null) {
        return;
    }

    // Spread out so pages do not all reconnect at once after a deploy.
    const delay = attemptDelay * (0.8 + Math.random() * 0.4);
    attemptTimer = setTimeout(attemptReconnect, delay);
}

function endAttempts() {
    clearTimeout(attemptTimer);
    attemptTimer = null;
    attemptDelay = firstAttemptDelay;
    document.removeEventListener("visibilitychange", attemptWhenDocumentBecomesVisible);
}

async function attemptReconnect() {
    if (attemptRunning) {
        return;
    }

    clearTimeout(attemptTimer);
    attemptTimer = null;
    attemptDelay = Math.min(attemptDelay * 2, longestAttemptDelay);
    attemptRunning = true;
    try {
        // Both answer false when the server was reached but no longer has the session, and throw when it was not reached.
        const successful = await Blazor.reconnect() || await Blazor.resumeCircuit();
        if (!successful) {
            location.reload();
        }
    } catch {
        scheduleAttempt();
    } finally {
        attemptRunning = false;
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

function attemptWhenDocumentBecomesVisible() {
    if (document.visibilityState === "visible") {
        attemptReconnect();
    }
}
