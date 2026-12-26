import { element, loadWorld, showError } from "./hub.js";

const form = document.querySelector("#yaml-form");
const groups = document.querySelector("#option-groups");
const status = document.querySelector("#yaml-status");
const importStatus = document.querySelector("#yaml-import-status");
const searchStatus = document.querySelector("#option-search-status");
const preview = document.querySelector("#yaml-preview");
const download = document.querySelector("#yaml-download");
const yaml = globalThis.jsyaml;
const yamlConfig = { schema: yaml.CORE_SCHEMA };

const presets = [
  ["Combo · Both goals", {}],
  ["Combo · Either goal", { combo_goal: "either" }],
  ["Combo · Rescue hunt", {
    Goal: "grub_hunt", GrubHuntGoal: 20,
    goal: "flea_hunt", flea_hunt_count: 15,
    shuffle_grubs_and_fleas: "on",
  }],
  ["Combo · Interior shuffle", { shuffle_entrances: "interiors", start_with_full_maps: true }],
  ["Hollow Knight only", { games: "hollow_knight_only" }],
  ["Hollow Knight · Godhome", {
    games: "hollow_knight_only", Goal: "godhome", RandomizeBossEssence: true, RandomizeBossGeo: true,
  }],
  ["Silksong only", { games: "silksong_only" }],
  ["Silksong · Sea of Sorrow", {
    games: "silksong_only", include_sea_of_sorrow: "true", fish_sanity: true,
  }],
];

const isMapping = value => value !== null && typeof value === "object" && !Array.isArray(value);
const integer = /^-?\d+$/;
const randomRange = /^random-range-(-?\d+)-(-?\d+)$/;

function toggleValue(value, option) {
  const key = String(value).toLowerCase();
  if (value === true || value === 1) return true;
  if (value === false || value === 0) return false;
  if (option.aliases) return Object.hasOwn(option.aliases, key) ? option.aliases[key] : undefined;
  if (["on", "1", "true", "yes", "enabled"].includes(key)) return true;
  if (typeof value === "string" && ["off", "0", "false", "none", "null", "no", "disabled"].includes(key)) return false;
  return undefined;
}

function display(value) {
  return typeof value === "string" ? value : JSON.stringify(value);
}

function parseField(raw, option) {
  if (option.kind === "text") return raw;
  const input = raw.trim();
  if (input.startsWith("{") || input.startsWith("[") || ["mapping", "list"].includes(option.kind)) {
    return yaml.load(input, yamlConfig);
  }
  if (option.kind === "toggle" && ["true", "false"].includes(input)) return input === "true";
  if (option.kind !== "textChoice" && integer.test(input)) return Number(input);
  return input;
}

function validateScalar(value, option) {
  if (option.kind === "text" || option.kind === "textChoice") return typeof value === "string";
  const keyword = typeof value === "string" ? value.toLowerCase() : value;
  if (keyword === "random") return true;
  if (option.kind === "toggle") return toggleValue(value, option) !== undefined;
  if (option.kind === "choice") {
    return [...option.choices, ...option.aliases, ...option.numbers].includes(keyword);
  }
  if (Number.isInteger(value)) {
    return (value >= option.min && value <= option.max) || Object.values(option.names).includes(value);
  }
  if (typeof keyword !== "string") return false;
  if (Object.hasOwn(option.names, keyword) || ["random-low", "random-middle", "random-high"].includes(keyword)) return true;
  const bounds = keyword.match(randomRange);
  return Boolean(bounds && Number(bounds[1]) >= option.min && Number(bounds[2]) <= option.max
    && Number(bounds[1]) <= Number(bounds[2]));
}

function validOption(value, option, allowed) {
  if (option.kind === "mapping" || option.kind === "list") {
    if (option.kind === "mapping" ? !isMapping(value) : !Array.isArray(value)) return false;
    if (option.counts && !Object.values(value).every(count => Number.isSafeInteger(count) && count >= 0)) return false;
    const entries = Array.isArray(value) ? value : Object.keys(value);
    return entries.every(key => (!option.names || allowed[option.names].has(key))
      && (!option.keys || (typeof key === "string" && option.keys.includes(option.casefold ? key.toLowerCase() : key))));
  }
  if (!isMapping(value)) return validateScalar(value, option);
  const weights = Object.entries(value);
  return weights.some(([, weight]) => weight > 0) && weights.every(([key, weight]) =>
    Number.isSafeInteger(weight) && weight >= 0
    && validateScalar(integer.test(key) && option.kind !== "text" && option.kind !== "textChoice" ? Number(key) : key, option));
}

function exportOption(value, option) {
  if (!["choice", "toggle"].includes(option.kind) || !isMapping(value)) return value;
  const weights = new Map();
  for (const [key, weight] of Object.entries(value)) {
    // Object keys are strings. Export the choice name so Archipelago does not receive a quoted numeric ID.
    const numeric = integer.test(key);
    const toggle = option.kind === "toggle" ? toggleValue(numeric ? Number(key) : key, option) : undefined;
    let name = key;
    if (toggle !== undefined) name = String(toggle);
    else if (numeric && option.kind === "choice") name = option.choices[option.numbers.indexOf(Number(key))];
    weights.set(name, (weights.get(name) ?? 0) + weight);
  }
  return Object.fromEntries(weights);
}

function choiceLabel(key) {
  return key.replace(/[_-]/g, " ").replace(/^./, first => first.toUpperCase());
}

function optionEditor(key, option) {
  const row = element("div", undefined, { class: "option-row", "data-key": key });
  const id = `option-${key}`;
  const label = element("label", option.label || key, { for: id });
  const suffix = option.kind === "range" ? ` · ${option.min}–${option.max}` : "";
  const detail = element("details", undefined, { class: "option-help", id: `${id}-hint` });
  detail.append(element("summary", `${key}${suffix}`));
  if (option.help) detail.append(element("p", option.help));
  if (option.kind === "mapping") detail.append(element("p", "Enter a mapping, for example {} or {name: 1}."));
  if (option.kind === "list") detail.append(element("p", "Enter a list, for example [] or [name]."));
  const attributes = { id, "aria-describedby": detail.id };
  const choices = option.kind === "toggle" ? ["false", "true"] : option.choices;
  const range = option.kind === "range";
  if (!choices && !range) {
    const input = element("textarea", undefined, { ...attributes, spellcheck: "false", rows: "2" });
    let original = option.default;
    row.append(label, input, detail);
    return {
      row, control: input,
      write(value) {
        original = value;
        input.value = display(value);
      },
      read: () => input.value === display(original) ? original : parseField(input.value, option),
    };
  }

  const select = element("select", undefined, attributes);
  const control = element("div", undefined, { class: "option-control" });
  const values = range
    ? ["number", ...Object.keys(option.names), "random", "random-low", "random-middle", "random-high"]
    : [...choices, "random"];
  const labels = { number: "Specific number", true: "On", false: "Off" };
  for (const value of values) select.append(element("option", labels[value] ?? choiceLabel(value), { value }));
  select.append(element("option", "Custom YAML…", { value: "custom-yaml" }));
  const number = range ? element("input", undefined, {
    type: "number", "aria-label": `${label.textContent} number`, min: option.min, max: option.max, step: 1,
  }) : null;
  const custom = element("textarea", undefined, {
    rows: 2, spellcheck: "false", "aria-label": `${label.textContent} custom YAML`,
    placeholder: "Enter a value or weighted mapping",
  });
  detail.append(element("p", "For weighted values, choose Custom YAML and enter a mapping such as {false: 1, true: 2} for a toggle."));
  function updateMode() {
    if (number) number.hidden = select.value !== "number";
    custom.hidden = select.value !== "custom-yaml";
  }
  select.addEventListener("input", updateMode);
  control.append(select);
  if (key === "combo_goal") {
    const note = element("small", "Applies when both games are enabled.", { id: `${id}-scope` });
    select.setAttribute("aria-describedby", `${detail.id} ${note.id}`);
    control.append(note);
  }
  if (number) control.append(number);
  control.append(custom);
  row.append(label, control, detail);
  return {
    row, control: select,
    write(value) {
      let selection = String(value);
      if (option.kind === "toggle") {
        const toggle = toggleValue(value, option);
        if (toggle !== undefined) selection = String(toggle);
      }
      if (range && Number.isInteger(value)) {
        selection = Object.keys(option.names).find(name => option.names[name] === value) ?? "number";
      }
      if (choices && option.numbers?.includes(value)) selection = option.choices[option.numbers.indexOf(value)];
      select.value = values.includes(selection) ? selection : "custom-yaml";
      if (number) number.value = select.value === "number" ? value : option.min;
      custom.value = select.value === "custom-yaml" ? display(value) : "";
      updateMode();
    },
    read() {
      if (select.value === "custom-yaml") return parseField(custom.value, option);
      if (select.value === "number") return number.valueAsNumber;
      return parseField(select.value, option);
    },
  };
}

loadWorld().then(world => {
  const options = new Map();
  const allowed = Object.fromEntries(Object.entries(world.names).map(([key, list]) => [key, new Set(list)]));
  const { slot, description, preset, file, search } = form.elements;
  let extras = {};
  let explicitKeys = new Set();
  let output = "";
  for (const group of world.groups) {
    const panel = element("details", undefined, { class: "option-group" });
    panel.open = group.name === "Combo";
    panel.append(element("summary", group.name));
    for (const [key, schema] of Object.entries(group.options)) {
      const editor = optionEditor(key, schema);
      options.set(key, { ...editor, schema, panel, alwaysExport: group.name === "Combo" });
      panel.append(editor.row);
    }
    groups.append(panel);
  }

  presets.forEach(([label, values], index) => {
    const supported = Object.entries(values).every(([key, value]) => {
      const editor = options.get(key);
      return editor && validOption(value, editor.schema, allowed);
    });
    if (supported) preset.append(element("option", label, { value: String(index) }));
  });

  // Search each row once, with its group's name available as a matching term.
  const searchText = node => node.textContent.toLowerCase();
  const panels = [...groups.children].map(panel => ({
    panel,
    name: searchText(panel.querySelector("summary")),
    wasOpen: panel.open,
    rows: [...panel.querySelectorAll(".option-row")].map(row => ({ row, text: searchText(row) })),
  }));
  let searching = false;

  function filterOptions() {
    const terms = search.value.toLowerCase().split(/\s+/).filter(Boolean);
    if (!terms.length) {
      for (const entry of panels) {
        for (const { row } of entry.rows) row.hidden = false;
        entry.panel.hidden = false;
        if (searching) entry.panel.open = entry.wasOpen;
      }
      searching = false;
      searchStatus.textContent = "";
      return;
    }
    if (!searching) for (const entry of panels) entry.wasOpen = entry.panel.open;
    searching = true;
    let count = 0;
    for (const entry of panels) {
      let shown = 0;
      for (const item of entry.rows) {
        const match = terms.every(term => item.text.includes(term) || entry.name.includes(term));
        item.row.hidden = !match;
        if (match) shown++;
      }
      entry.panel.hidden = shown === 0;
      entry.panel.open = shown > 0;
      count += shown;
    }
    searchStatus.textContent = count
      ? `${count} setting${count === 1 ? "" : "s"} match.`
      : "No settings match.";
  }

  search.addEventListener("input", filterOptions);
  // Enter would submit the form and download the YAML.
  search.addEventListener("keydown", event => {
    if (event.key === "Enter") event.preventDefault();
  });

  function applyValues(values) {
    explicitKeys = new Set(Object.keys(values));
    for (const [key, editor] of options) {
      editor.write(Object.hasOwn(values, key) ? values[key] : editor.schema.default);
    }
  }

  function validate(revealErrors = false) {
    const invalid = [];
    const playerName = slot.value.trim();
    if (!playerName || [...playerName].length > 16) invalid.push("Enter a slot name of 1–16 characters.");
    const values = {};
    for (const [key, editor] of options) {
      const { schema, control, panel, alwaysExport } = editor;
      let valid = false;
      try {
        const value = editor.read();
        valid = validOption(value, schema, allowed);
        const comparable = schema.kind === "range" && Object.hasOwn(schema.names, value) ? schema.names[value] : value;
        if (valid && (alwaysExport || explicitKeys.has(key) || JSON.stringify(comparable) !== JSON.stringify(schema.default))) {
          values[key] = exportOption(value, schema);
        }
      } catch { /* Malformed values are reported beside the option key below. */ }
      control.setAttribute("aria-invalid", String(!valid));
      editor.row.classList.toggle("invalid-option", !valid);
      if (!valid) {
        invalid.push(`Check ${schema.label || key}.`);
        if (revealErrors) panel.open = true;
      }
    }
    if (invalid.length) {
      status.textContent = invalid.join(" ");
      output = "";
    } else {
      output = yaml.dump({
        name: playerName,
        game: world.game,
        ...(description.value.trim() ? { description: description.value } : {}),
        ...extras,
        [world.game]: values,
      }, { lineWidth: -1, quotingType: '"' });
      status.textContent = "YAML is ready to download.";
    }
    preview.value = output;
    preview.placeholder = output ? "" : "Fix the highlighted settings to update the preview.";
    download.disabled = !output;
  }

  form.addEventListener("input", event => {
    if (event.target === file || event.target === preset || event.target === search) return;
    // A hand-edited setting no longer matches the chosen preset.
    if (groups.contains(event.target)) preset.value = "";
    validate();
  });
  form.addEventListener("submit", event => {
    event.preventDefault();
    validate();
    if (!output) return;
    const url = URL.createObjectURL(new Blob([output], { type: "text/yaml;charset=utf-8" }));
    element("a", undefined, { href: url, download: `${slot.value.trim().replace(/[^a-z0-9_-]/gi, "_")}.yaml` }).click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  });
  preset.addEventListener("change", () => {
    if (!preset.value) return;
    applyValues(presets[Number(preset.value)][1]);
    validate();
  });
  file.addEventListener("change", async () => {
    const selected = file.files[0];
    if (!selected) return;
    importStatus.textContent = "";
    try {
      if (selected.size > 1024 * 1024) throw new Error("Choose a YAML file under 1 MB.");
      const data = yaml.load(await selected.text(), yamlConfig);
      if (!isMapping(data) || data.game !== world.game || !isMapping(data[world.game])) {
        throw new Error(`Choose a single-slot YAML for ${world.game}.`);
      }
      const rootKeys = new Set(["name", "game", "description", "requires", world.game]);
      const unknown = [...Object.keys(data).filter(key => !rootKeys.has(key)),
        ...Object.keys(data[world.game]).filter(key => !options.has(key))];
      if (unknown.length) throw new Error(`Unsupported YAML keys: ${unknown.join(", ")}.`);
      if (typeof data.name !== "string" || (data.description !== undefined && typeof data.description !== "string")) {
        throw new Error("Slot name and description must be text.");
      }
      slot.value = data.name;
      description.value = data.description ?? "";
      extras = Object.hasOwn(data, "requires") ? { requires: data.requires } : {};
      applyValues(data[world.game]);
      preset.value = "";
      validate(true);
      importStatus.textContent = `Imported ${selected.name}.`;
    } catch (error) {
      importStatus.textContent = error.message;
    } finally {
      file.value = "";
    }
  });
  applyValues({});
  form.hidden = false;
  validate();
}).catch(showError);
