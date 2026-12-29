// The dashboard card: the app's own tile for one item, framed through the app's ingress the way Home
// Assistant's app panel opens it (frontend src/data/hassio/ingress.ts, src/panels/app/ha-panel-app.ts).

const settings = /*settings*/null;

const KEEP_ALIVE_MS = 60000;
const RETRY = `${settings.type}-retry`;

// By language, not region, and both written forms of Norwegian are one.
function primary(tag) {
  const language = String(tag || "").toLowerCase().split("-")[0];
  return language === "no" || language === "nn" ? "nb" : language;
}

function textsFor(hass) {
  const asked = primary(hass?.language || navigator.language);
  const held = Object.keys(settings.texts).find((tag) => primary(tag) === asked);
  return settings.texts[held || settings.fallback];
}

// Only what the card sets reaches the page, which holds its own defaults and limits.
function pageQuery(config, theme) {
  const query = new URLSearchParams({ theme });
  for (const key of ["hours_back", "hours_ahead", "layout"]) {
    if (config[key] !== undefined && config[key] !== null && config[key] !== "") {
      query.set(key, String(config[key]));
    }
  }
  if (config.setpoints === true) {
    query.set("setpoints", "true");
  }
  return query.toString();
}

// One session for every card of this app on the page, as the panel keeps one per app.
let shared = null;
let keepAlive = null;
let latestHass = null;
let knownItems = [];

function setCookie(session) {
  document.cookie = `ingress_session=${session};path=/api/hassio_ingress/;SameSite=Strict${
    location.protocol === "https:" ? ";Secure" : ""
  }`;
}

async function createSession(hass) {
  const answer = await hass.callWS({ type: "supervisor/ingress/session", slug: settings.slug });
  setCookie(answer.session);
  return answer.session;
}

async function openApp(hass) {
  const info = await hass.callWS({ type: "supervisor/ingress/info", slug: settings.slug });
  if (info.state !== "started" || !info.ingress_url) {
    return { said: "notRunning" };
  }
  return { url: info.ingress_url, session: await createSession(hass) };
}

function theApp(hass) {
  latestHass = hass;
  if (!shared) {
    shared = openApp(hass).catch(() => ({ said: "cannotOpen" }));
    shared.then((app) => {
      // Only an open app is kept; anything else is asked again at the next beat.
      if (!app.session) {
        shared = null;
      }
    });
  }
  if (!keepAlive) {
    keepAlive = setInterval(refresh, KEEP_ALIVE_MS);
    document.addEventListener("visibilitychange", () => !document.hidden && refresh());
  }
  return shared;
}

async function refresh() {
  if (!shared || !latestHass) {
    window.dispatchEvent(new Event(RETRY));
    return;
  }
  const app = await shared;
  if (!app.session) {
    return;
  }
  try {
    await latestHass.callWS({ type: "supervisor/ingress/validate_session", session: app.session });
  } catch (_expired) {
    try {
      app.session = await createSession(latestHass);
    } catch (_failed) {
      shared = null;
      window.dispatchEvent(new Event(RETRY));
    }
  }
}

// What the app offers, or null where it cannot be asked.
async function fetchItems(hass) {
  if (!hass) {
    return null;
  }
  const app = await theApp(hass);
  if (!app.session) {
    return null;
  }
  try {
    const answer = await fetch(`${app.url}card/items`, { credentials: "same-origin" });
    if (!answer.ok) {
      return null;
    }
    knownItems = await answer.json();
    return knownItems;
  } catch (_failed) {
    return null;
  }
}

class AdaptiveCard extends HTMLElement {
  // The editor hands this no hass, so the last one a card saw is used.
  static async getConfigForm() {
    const words = textsFor(latestHass);
    const items = await fetchItems(latestHass);
    const hours = (name, min, max) => ({ name, selector: { number: { min, max, step: 1, mode: "box" } } });
    const labels = {
      [settings.itemField]: words.item,
      hours_back: words.hoursBack,
      hours_ahead: words.hoursAhead,
      setpoints: words.marks,
      layout: words.heading,
    };
    return {
      schema: [
        {
          name: settings.itemField,
          required: true,
          selector: items
            ? { select: { mode: "dropdown", options: items.map((item) => ({ value: item.id, label: item.name })) } }
            : { text: {} },
        },
        hours("hours_back", 1, settings.mostBack),
        ...(settings.mostAhead > 0 ? [hours("hours_ahead", 0, settings.mostAhead)] : []),
        ...(settings.hasMarks ? [{ name: "setpoints", selector: { boolean: {} } }] : []),
        {
          name: "layout",
          selector: {
            select: {
              mode: "dropdown",
              options: [
                { value: "one_line", label: words.oneLine },
                { value: "two_lines", label: words.twoLines },
              ],
            },
          },
        },
      ],
      computeLabel: (field) => labels[field.name] || field.name,
    };
  }

  static getStubConfig(hass) {
    latestHass = hass || latestHass;
    return { [settings.itemField]: knownItems[0]?.id ?? "" };
  }

  constructor() {
    super();
    this._retry = () => this._hass && this._open();
    // The card page reports its height, which changes with what the tile shows.
    this._height = (event) => {
      if (this._frame && event.source === this._frame.contentWindow && event.data?.type === `${settings.app}/height`) {
        this._frame.style.height = `${event.data.height}px`;
      }
    };
    this.attachShadow({ mode: "open" }).innerHTML = `
      <style>
        ha-card { height: 100%; overflow: hidden; cursor: pointer; }
        iframe { display: block; width: 100%; height: 96px; border: 0; pointer-events: none; background: transparent; }
        p { margin: 0; padding: 16px; color: var(--secondary-text-color); }
      </style>
      <ha-card></ha-card>`;
    this._card = this.shadowRoot.querySelector("ha-card");
    this._card.addEventListener("click", () => this._press());
  }

  setConfig(config) {
    this._config = config || {};
    this._shown = null;
    if (this._hass) {
      this._open();
    }
  }

  set hass(hass) {
    const first = !this._hass;
    this._hass = hass;
    latestHass = hass;
    if (first) {
      this._open();
    } else if (this._app?.url) {
      this._show();
    }
  }

  connectedCallback() {
    window.addEventListener(RETRY, this._retry);
    window.addEventListener("message", this._height);
  }

  disconnectedCallback() {
    window.removeEventListener(RETRY, this._retry);
    window.removeEventListener("message", this._height);
  }

  getCardSize() {
    return 4;
  }

  getGridOptions() {
    return { columns: 6, min_columns: 3 };
  }

  get _item() {
    return this._config?.[settings.itemField];
  }

  async _open() {
    if (!this._item) {
      this._say("choose");
      return;
    }
    this._app = await theApp(this._hass);
    if (this._app.said) {
      this._say(this._app.said);
    } else {
      this._show();
    }
  }

  _show() {
    // Also covers an _open() still waiting on the app while the choice is cleared.
    if (!this._item) {
      this._say("choose");
      return;
    }
    const theme = this._hass.themes?.darkMode ? "dark" : "light";
    const src = `${this._app.url}${settings.address}/${encodeURIComponent(this._item)}/card?${pageQuery(this._config, theme)}`;
    if (this._shown === src) {
      return;
    }
    this._shown = src;
    this._frame = document.createElement("iframe");
    this._frame.src = src;
    this._frame.tabIndex = -1;
    this._frame.title = textsFor(this._hass).name;
    this._card.replaceChildren(this._frame);
  }

  _say(key) {
    this._shown = null;
    this._frame = null;
    const line = document.createElement("p");
    line.textContent = textsFor(this._hass)[key];
    this._card.replaceChildren(line);
  }

  _press() {
    if (!this._item) {
      return;
    }
    history.pushState(null, "", `/app/${settings.slug}/${settings.address}/${encodeURIComponent(this._item)}`);
    window.dispatchEvent(new CustomEvent("location-changed", { detail: { replace: false } }));
  }
}

if (!customElements.get(settings.type)) {
  customElements.define(settings.type, AdaptiveCard);
  window.customCards = window.customCards || [];
  window.customCards.push({
    type: settings.type,
    name: textsFor(null).name,
    description: textsFor(null).description,
  });
}
