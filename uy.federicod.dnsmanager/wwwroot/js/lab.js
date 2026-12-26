"use strict";

function initExplorer(explorer) {
    const list = explorer.querySelector('[role="tablist"]');
    const tabs = Array.from(list.querySelectorAll('[role="tab"]'));
    function selectTab(next) {
        for (const tab of tabs) {
            const active = tab === next;
            const example = document.getElementById(tab.getAttribute("aria-controls"));
            tab.setAttribute("aria-selected", String(active));
            tab.tabIndex = active ? 0 : -1;
            example.hidden = !active;
            example.setAttribute("role", "tabpanel");
            example.setAttribute("aria-labelledby", tab.id);
        }
    }
    tabs.forEach((tab, index) => {
        tab.addEventListener("click", () => selectTab(tab));
        tab.addEventListener("keydown", event => {
            const targets = {
                ArrowLeft: (index + tabs.length - 1) % tabs.length,
                ArrowRight: (index + 1) % tabs.length,
                Home: 0,
                End: tabs.length - 1
            };
            if (!Object.hasOwn(targets, event.key)) return;
            event.preventDefault();
            const next = tabs[targets[event.key]];
            selectTab(next);
            next.focus();
        });
    });
    selectTab(tabs[0]);
    list.hidden = false;
    initQueryCarousels(explorer);
}

function initQueryCarousels(explorer) {
    const consoles = Array.from(explorer.querySelectorAll(".terminal"), terminal => ({
        terminal,
        bar: terminal.querySelector(".terminal-bar"),
        buttons: Array.from(terminal.querySelectorAll("[data-console]")),
        track: terminal.querySelector(".terminal-track"),
        status: terminal.querySelector(".console-position")
    }));
    if (!consoles.length) return;

    // A student comparing records should stay in the same console.
    const count = consoles[0].buttons.length;
    let current = 0;
    function selectConsole(index) {
        current = (index + count) % count;
        for (const { buttons, track, status } of consoles) {
            buttons.forEach((button, position) => {
                button.setAttribute("aria-pressed", String(position === current));
                track.children[position].inert = position !== current;
            });
            track.style.transform = "translateX(" + (-100 * current) + "%)";
            status.textContent = (current + 1) + " de " + count;
            status.setAttribute("aria-label", buttons[current].textContent.trim() + ", " + status.textContent);
        }
    }

    for (const { terminal, bar, buttons, track } of consoles) {
        terminal.setAttribute("aria-roledescription", "carrusel");
        bar.hidden = false;
        buttons.forEach((button, index) => button.addEventListener("click", () => selectConsole(index)));
        for (const arrow of bar.querySelectorAll("[data-step]")) {
            arrow.addEventListener("click", () => selectConsole(current + Number(arrow.dataset.step)));
        }
        bar.addEventListener("keydown", event => {
            const targets = { ArrowLeft: current - 1, ArrowRight: current + 1, Home: 0, End: count - 1 };
            if (!Object.hasOwn(targets, event.key)) return;
            event.preventDefault();
            selectConsole(targets[event.key]);
            buttons[current].focus();
        });

        let start = null;
        track.addEventListener("pointerdown", event => {
            if (event.isPrimary && event.pointerType === "touch") start = event;
        });
        track.addEventListener("pointercancel", () => { start = null; });
        track.addEventListener("pointerup", event => {
            if (start?.pointerId !== event.pointerId) return;
            const dx = event.clientX - start.clientX;
            const dy = event.clientY - start.clientY;
            start = null;
            if (Math.abs(dx) > 45 && Math.abs(dx) > Math.abs(dy) * 1.5)
                selectConsole(current + (dx < 0 ? 1 : -1));
        });
    }
    selectConsole(0);
}

document.querySelectorAll(".explorer").forEach(initExplorer);
function showAnchor() {
    const target = document.getElementById(location.hash.slice(1));
    if (target instanceof HTMLDetailsElement) target.open = true;
    if (document.body.classList.contains("home")) {
        const home = document.querySelector(".navigation a");
        const guide = document.querySelector('.navigation a[href$="#guia"]');
        const inGuide = ["#guia", "#acceso", "#ejercicios"].includes(location.hash);
        (inGuide ? home : guide).removeAttribute("aria-current");
        (inGuide ? guide : home).setAttribute("aria-current", inGuide ? "location" : "page");
    }
}
document.querySelector(".practice-link")?.addEventListener("click", () => {
    document.getElementById("ejercicios").open = true;
});
window.addEventListener("hashchange", showAnchor);
showAnchor();

const account = document.querySelector(".account");
if (account) {
    document.addEventListener("click", event => {
        if (!account.contains(event.target)) account.open = false;
    });
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && account.open) {
            account.open = false;
            account.querySelector("summary").focus();
        }
    });
}

const searchName = document.querySelector(".search-entry #domain");
if (searchName) {
    const previewName = () => {
        for (const label of document.querySelectorAll("[data-preview]"))
            label.textContent = searchName.value.trim().toLowerCase() || searchName.placeholder;
    };
    searchName.addEventListener("input", () => {
        document.querySelector("#name-error").textContent = "";
        searchName.removeAttribute("aria-invalid");
        previewName();
    });
    previewName();
}

function initRegistration(form) {
    const hosted = form.querySelector("#hostedFields");
    const delegated = form.querySelector("#delegatedFields");
    const target = form.elements.HostedTarget;
    const values = { A: "", CNAME: "" };
    let previousType = form.elements.HostedRecordType.value;

    function updateFields() {
        const here = form.elements.DelegationType.value === "Hosted";
        const type = form.elements.HostedRecordType.value;
        if (type !== previousType) {
            values[previousType] = target.value;
            target.value = values[type] || "";
            previousType = type;
        }
        hosted.hidden = !here;
        delegated.hidden = here;
        target.required = here;
        form.elements.Nameservers.required = !here;
        const alias = type === "CNAME";
        target.placeholder = alias ? "app.proveedor.example" : "192.0.2.10";
        target.inputMode = alias ? "url" : "decimal";
        form.querySelector("#targetLabel").textContent = alias ? "Nombre de destino" : "Dirección IPv4";
        form.querySelector("#targetHint").textContent = alias
            ? "Ingresá el nombre completo que te dio tu plataforma, sin protocolo, puerto ni ruta."
            : "Usá la IPv4 del servidor de la práctica. La dirección del ejemplo no aloja un sitio web.";
    }
    form.addEventListener("change", updateFields);
    updateFields();
}
document.querySelectorAll("#registerForm").forEach(initRegistration);

function initRecordForm(form) {
    const select = form.elements.RecordType;
    const content = form.elements.RecordContent;
    const fields = {
        A: ["Dirección IPv4", "192.0.2.10", "Usá la IPv4 del servidor de la práctica."],
        CNAME: ["Nombre de destino", "app.proveedor.example", "Ingresá el nombre completo. Se admiten guiones bajos y un punto final."],
        TXT: ["Texto", "hola-dns", "Este texto será público. No incluyas datos personales ni secretos."],
        MX: ["Servidor de correo", "correo.proveedor.example", "Ingresá el nombre completo del servidor de correo."]
    };
    function updateFields() {
        const [label, placeholder, help] = fields[select.value];
        form.elements.RecordName.placeholder = select.value === "TXT" ? "prueba" : "www";
        form.querySelector("#contentLabel").textContent = label;
        form.querySelector("#contentHint").textContent = help;
        content.placeholder = placeholder;
        content.inputMode = select.value === "A" ? "decimal" : "text";
        form.querySelector("#priorityRow").hidden = select.value !== "MX";
        form.elements.RecordPriority.disabled = select.value !== "MX";
        form.elements.RecordPriority.required = select.value === "MX";
    }
    select.addEventListener("change", updateFields);
    updateFields();
    const cancel = form.querySelector("[data-close]");
    cancel.hidden = false;
    cancel.addEventListener("click", () => {
        const details = form.closest("details");
        details.open = false;
        details.querySelector("summary").focus();
    });
}
document.querySelectorAll("#recordForm").forEach(initRecordForm);

function initTable(container) {
    const table = container.querySelector("table");
    const body = table.tBodies[0];
    const rows = Array.from(body.rows);
    const tools = container.querySelector(".list-tools");
    const search = tools.querySelector("input");
    const pager = container.querySelector(".pagination");
    const size = pager.querySelector("select");
    const prev = pager.querySelector("[data-prev]");
    const next = pager.querySelector("[data-next]");
    const sortable = table.querySelectorAll("th[data-sort]");
    const collator = new Intl.Collator("es", { numeric: true, sensitivity: "base" });
    // Index record data only, without console names, commands or action labels.
    const text = row => Array.from(sortable, header => row.cells[header.cellIndex].textContent.trim()).join(" ").toLowerCase();
    const index = new Map(rows.map(row => [row, text(row)]));
    let page = 0;
    function showRows() {
        const limit = Number(size.value);
        const term = search.value.trim().toLowerCase();
        const filtered = rows.filter(row => index.get(row).includes(term));
        const start = page * limit;
        const visible = new Set(filtered.slice(start, start + limit));
        rows.forEach(row => row.hidden = !visible.has(row));
        tools.querySelector("[role=status]").textContent = filtered.length
            ? (start + 1) + "–" + (start + visible.size) + " de " + filtered.length
            : "";
        container.querySelector(".no-results").hidden = filtered.length > 0;
        pager.hidden = rows.length <= 10;
        prev.disabled = page === 0;
        next.disabled = start + limit >= filtered.length;
    }
    for (const header of sortable) {
        const button = document.createElement("button");
        button.textContent = header.textContent;
        button.type = "button";
        header.replaceChildren(button);
        button.addEventListener("click", () => {
            const ascending = header.getAttribute("aria-sort") !== "ascending";
            for (const th of sortable) th.removeAttribute("aria-sort");
            header.setAttribute("aria-sort", ascending ? "ascending" : "descending");
            const value = row => row.cells[header.cellIndex].textContent.trim();
            rows.sort((a, b) => collator.compare(value(a), value(b)) * (ascending ? 1 : -1));
            body.replaceChildren(...rows);
            page = 0;
            showRows();
        });
    }
    search.addEventListener("input", () => { page = 0; showRows(); });
    size.addEventListener("change", () => { page = 0; showRows(); });
    prev.addEventListener("click", () => { page--; showRows(); });
    next.addEventListener("click", () => { page++; showRows(); });
    tools.hidden = rows.length < 2;
    showRows();
}
document.querySelectorAll("[data-list]").forEach(initTable);

let toastTimer;
function initQueryCopy(container) {
    const controls = container.querySelector(".query-controls");
    const select = controls.querySelector("select");
    const button = controls.querySelector("button");
    const commands = Object.fromEntries(Array.from(container.querySelectorAll("code[data-command]"),
        code => [code.dataset.command, code.textContent]));
    const label = button.getAttribute("aria-label");
    function selection() {
        const key = select.value === "mac" || select.value === "linux" ? "dig" : select.value;
        return { command: commands[key], consoleName: select.selectedOptions[0].textContent };
    }
    function updatePreview() {
        const { command, consoleName } = selection();
        button.title = command;
        button.setAttribute("aria-label", label + " para " + consoleName);
    }
    select.addEventListener("change", updatePreview);
    updatePreview();
    button.addEventListener("click", async () => {
        const { command, consoleName } = selection();
        try {
            await navigator.clipboard.writeText(command);
        } catch {
            window.prompt("Copiá la consulta para " + consoleName + ".", command);
            return;
        }
        const toast = document.querySelector(".toast");
        toast.textContent = "Consulta copiada para " + consoleName + ".";
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => toast.textContent = "", 3200);
    });
    container.querySelector("details").hidden = true;
    controls.hidden = false;
}
document.querySelectorAll("[data-query-copy]").forEach(initQueryCopy);

for (const form of document.querySelectorAll("form[data-busy]")) {
    form.addEventListener("submit", event => {
        if (form.matches('[aria-busy="true"]') || (form.dataset.confirm && !window.confirm(form.dataset.confirm))) {
            event.preventDefault();
            return;
        }
        form.setAttribute("aria-busy", "true");
        event.submitter?.setAttribute("aria-busy", "true");
    });
}
window.addEventListener("pageshow", () => {
    document.querySelectorAll("[aria-busy]").forEach(el => el.removeAttribute("aria-busy"));
});
document.querySelector(".notice.error, .validation-summary-errors, .field-validation-error")?.focus();

function initPractice(practice) {
    const choices = {
        A: "A vincula un nombre con una IPv4.",
        CNAME: "CNAME crea un alias de otro nombre.",
        TXT: "TXT publica texto.",
        MX: "MX indica a qué servidor enviar correo.",
        NS: "NS delega la resolución en servidores de nombres."
    };
    const exercises = Array.from(practice.querySelectorAll(".exercise"));
    exercises.forEach((exercise, index) => {
        const options = exercise.querySelector(".options");
        const feedback = exercise.querySelector(".feedback");
        const next = exercise.querySelector(".advance");
        const solution = exercise.querySelector(".solution");
        const answer = solution.querySelector("p").textContent;
        exercise.hidden = index > 0;
        options.hidden = false;
        solution.hidden = true;
        options.addEventListener("click", event => {
            const chosen = event.target.closest("button");
            if (!chosen) return;
            const correct = chosen.value === exercise.dataset.answer;
            for (const button of options.children) {
                button.classList.toggle("correct", button === chosen && correct);
                button.classList.toggle("wrong", button === chosen && !correct);
            }
            feedback.textContent = correct
                ? "¡Correcto! " + answer + (index === exercises.length - 1 ? " Completaste los cinco casos." : "")
                : choices[chosen.value] + " Probá con otro tipo de registro.";
            next.hidden = !correct;
        });
        next.addEventListener("click", () => {
            exercise.hidden = true;
            next.hidden = true;
            feedback.textContent = "";
            for (const button of options.children) button.classList.remove("correct", "wrong");
            const upcoming = exercises[(index + 1) % exercises.length];
            upcoming.hidden = false;
            upcoming.querySelector("h3").focus();
        });
    });
}
document.querySelectorAll(".practice").forEach(initPractice);
