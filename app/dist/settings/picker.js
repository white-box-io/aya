// A searchable list for long choices. The <select data-search> stays in the page, hidden, and keeps the
// value, so the rest of the code reads and fills it as usual.
import { clone } from "./shared.js";

const SEARCH_FROM = 9;
let count = 0;

export function addPickers() {
  for (const select of document.querySelectorAll("select[data-search]")) addPicker(select);
}

// "nvidia/moonshotai/kimi-k3.1-pro" reads best as its last part, with the rest beside it.
export function splitName(name) {
  const cut = name.lastIndexOf("/");
  return cut < 0 ? { name, from: "" } : { name: name.slice(cut + 1), from: name.slice(0, cut) };
}

function addPicker(select) {
  const picker = clone("pickerTemplate");
  const button = picker.querySelector(".picker-button");
  const label = button.querySelector("span");
  const panel = picker.querySelector(".picker-panel");
  const search = panel.querySelector("input");
  const list = panel.querySelector("ul");
  const empty = panel.querySelector("p");
  let rows = [];
  let active = null;

  list.id = `pickerList${++count}`;
  label.id = `pickerValue${count}`;
  search.setAttribute("aria-controls", list.id);
  button.setAttribute("aria-labelledby", `${select.getAttribute("aria-labelledby")} ${label.id}`);
  list.setAttribute("aria-labelledby", select.getAttribute("aria-labelledby"));
  button.popoverTargetElement = panel;
  select.after(picker);

  function showValue() {
    const chosen = select.selectedOptions[0]?.text ?? "";
    label.textContent = splitName(chosen).name;
    button.title = chosen;
    button.disabled = select.disabled;
  }

  function makeRow(option, index) {
    const row = clone("pickerOptionTemplate");
    const { name, from } = splitName(option.text);
    row.id = `${list.id}-${index}`;
    row.dataset.value = option.value;
    row.dataset.words = `${option.text} ${option.value}`.toLowerCase();
    row.title = option.text;
    row.setAttribute("aria-selected", String(option.selected));
    row.querySelector("b").textContent = name;
    row.querySelector("small").textContent = from;
    return row;
  }

  function activate(row, scroll = true) {
    active?.classList.remove("active");
    active = row ?? null;
    active?.classList.add("active");
    if (active) search.setAttribute("aria-activedescendant", active.id);
    else search.removeAttribute("aria-activedescendant");
    if (scroll) active?.scrollIntoView({ block: "nearest" });
  }

  const visibleRows = () => rows.filter((row) => !row.hidden);

  function filter() {
    const words = search.value.toLowerCase().split(/\s+/).filter(Boolean);
    for (const row of rows) row.hidden = !words.every((word) => row.dataset.words.includes(word));
    empty.hidden = visibleRows().length > 0;
    list.scrollTop = 0;
    activate(visibleRows()[0]);
  }

  function choose(row) {
    panel.hidePopover();
    if (!row || row.dataset.value === select.value) return;
    select.value = row.dataset.value;
    showValue();
    select.dispatchEvent(new Event("change", { bubbles: true }));
  }

  function move(step) {
    const visible = visibleRows();
    const next = visible.indexOf(active) + step;
    activate(visible[Math.max(0, Math.min(visible.length - 1, next))]);
  }

  panel.addEventListener("beforetoggle", (event) => {
    if (event.newState !== "open") return;
    search.value = "";
    rows = [...select.options].map(makeRow);
    list.replaceChildren(...rows);
    empty.hidden = true;
    panel.classList.toggle("short", rows.length < SEARCH_FROM);
  });

  panel.addEventListener("toggle", (event) => {
    if (event.newState !== "open") return;
    search.focus();
    activate(rows.find((row) => row.getAttribute("aria-selected") === "true") ?? rows[0], false);
    active?.scrollIntoView({ block: "center" });
  });

  search.addEventListener("input", (event) => {
    event.stopPropagation();
    filter();
  });

  search.addEventListener("keydown", (event) => {
    const steps = { ArrowDown: 1, ArrowUp: -1, PageDown: 7, PageUp: -7 };
    if (steps[event.key]) move(steps[event.key]);
    else if (event.key === "Enter") choose(active);
    else return;
    event.preventDefault();
  });

  list.addEventListener("pointermove", (event) => {
    const row = event.target.closest("li");
    if (row && row !== active) activate(row, false);
  });
  list.addEventListener("click", (event) => {
    const row = event.target.closest("li");
    if (row) choose(row);
  });

  new MutationObserver(showValue).observe(select, { childList: true, attributeFilter: ["disabled"] });
  showValue();
}
