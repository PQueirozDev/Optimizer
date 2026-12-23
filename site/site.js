(() => {
  "use strict";
  const $$ = (s, root = document) => [...root.querySelectorAll(s)];
  const repo = "PQueirozDev/Optimizer";

  // ---- Menu do celular
  const nav = document.querySelector(".nav"), menu = document.querySelector(".menu");
  const setMenu = open => {
    nav.classList.toggle("open", open);
    menu.setAttribute("aria-expanded", String(open));
    menu.setAttribute("aria-label", open ? "Fechar menu" : "Abrir menu");
    document.documentElement.style.overflow = open ? "hidden" : "";
  };
  menu?.addEventListener("click", () => setMenu(menu.getAttribute("aria-expanded") !== "true"));
  $$(".nav-links a").forEach(a => a.addEventListener("click", () => setMenu(false)));
  addEventListener("keydown", e => { if (e.key === "Escape" && nav?.classList.contains("open")) { setMenu(false); menu.focus(); } });
  matchMedia("(min-width:761px)").addEventListener("change", () => nav && setMenu(false));

  // ---- Entrada das seções e frase que acende palavra por palavra
  const once = (targets, className, options) => {
    const seen = new IntersectionObserver(entries => entries.forEach(e => {
      if (!e.isIntersecting && e.boundingClientRect.top > 0) return;
      e.target.classList.add(className); seen.unobserve(e.target);
    }), options);
    targets.forEach(t => seen.observe(t));
  };
  once($$(".rise"), "in", { rootMargin: "0px 0px -8% 0px" });
  const words = $$("[data-words]").flatMap(p => {
    const text = p.textContent.trim().split(/\s+/);
    p.replaceChildren(...text.flatMap((w, i) => { const s = document.createElement("span"); s.textContent = w; return i ? [" ", s] : [s]; }));
    return $$("span", p);
  });
  words.forEach((w, i) => { w.style.transitionDelay = `${(i % 6) * 60}ms`; });
  once(words, "on", { rootMargin: "0px 0px -32% 0px" });

  // ---- Leitor de ajustes (abas)
  $$("[role=tablist]").forEach(list => {
    const tabs = $$("[role=tab]", list);
    const pick = tab => tabs.forEach(t => {
      const on = t === tab;
      t.setAttribute("aria-selected", String(on)); t.tabIndex = on ? 0 : -1;
      document.getElementById(t.getAttribute("aria-controls")).hidden = !on;
    });
    tabs.forEach((t, i) => {
      t.addEventListener("click", () => pick(t));
      t.addEventListener("keydown", e => {
        const step = { ArrowDown: 1, ArrowRight: 1, ArrowUp: -1, ArrowLeft: -1 }[e.key];
        if (!step) return;
        e.preventDefault();
        const next = tabs[(i + step + tabs.length) % tabs.length]; pick(next); next.focus();
      });
    });
  });

  // ---- Copiar comandos
  $$("[data-copy]").forEach(b => b.addEventListener("click", async () => {
    const label = b.querySelector("span"), before = label.textContent;
    try { await navigator.clipboard.writeText(document.getElementById(b.dataset.copy).textContent.trim()); label.textContent = "Copiado"; }
    catch { label.textContent = "Selecione e copie"; }
    setTimeout(() => { label.textContent = before; }, 2000);
  }));

  // ---- Ampliar telas
  const view = document.querySelector("dialog.view");
  $$(".zoom").forEach(b => b.addEventListener("click", () => {
    const from = b.querySelector("img"), to = view.querySelector("img");
    to.src = from.src; to.alt = from.alt;
    view.querySelector("p").textContent = b.dataset.name;
    view.showModal();
  }));
  view?.addEventListener("click", e => { if (e.target === view) view.close(); });

  // ---- Versões, direto das releases oficiais. Sem resposta, os botões seguem para a página do GitHub.
  const valid = v => {
    if (!v || !/^v\d+\.\d+\.\d+$/.test(v.tag ?? "") || !Array.isArray(v.list)) return false;
    try {
      const u = new URL(v.url);
      return u.origin === "https://github.com" && u.pathname.startsWith(`/${repo}/releases/download/`) && /\/Qrztweaks-Setup-v[\d.]+\.exe$/.test(u.pathname);
    } catch { return false; }
  };
  const date = iso => new Date(iso).toLocaleDateString("pt-BR", { day: "numeric", month: "long", year: "numeric" });
  const el = (tag, text, className) => { const n = document.createElement(tag); if (text) n.textContent = text; if (className) n.className = className; return n; };
  const box = document.getElementById("versoes");
  const show = v => {
    $$("[data-download]").forEach(a => { a.href = v.url; });
    $$("[data-version]").forEach(n => { n.textContent = `Versão ${v.tag.slice(1)}`; });
    // Tudo entra como texto, nunca como HTML
    box?.replaceChildren(...v.list.map(r => {
      const item = el("article", "", "release"), head = el("div"), list = el("ul"), time = el("time", date(r.date));
      time.dateTime = r.date; head.append(el("h3", r.tag, "num"), time);
      list.append(...r.notes.map(n => el("li", n))); item.append(head, list); return item;
    }));
  };
  const failed = () => {
    if (!box || box.querySelector(".release")) return;
    const p = el("p", "Não foi possível carregar as versões agora. "), a = el("a", "Abrir as versões no GitHub");
    a.href = `https://github.com/${repo}/releases`; p.append(a); box.replaceChildren(p);
  };
  const key = "qrztweaks-releases";
  try {
    const saved = JSON.parse(sessionStorage.getItem(key) || "null");
    if (saved && Date.now() - saved.at < 600000 && valid(saved)) { show(saved); return; }
  } catch { /* o cache é opcional */ }
  fetch(`https://api.github.com/repos/${repo}/releases?per_page=6`, { headers: { Accept: "application/vnd.github+json" }, signal: AbortSignal.timeout(8000) })
    .then(r => r.ok ? r.json() : Promise.reject()).then(all => {
      const list = all.filter(r => !r.draft && !r.prerelease);
      const setup = list[0]?.assets?.find(a => /^Qrztweaks-Setup-v[\d.]+\.exe$/.test(a.name));
      const v = { at: Date.now(), tag: list[0]?.tag_name, url: setup?.browser_download_url, list: list.slice(0, 5).map(r => ({
        tag: r.tag_name, date: r.published_at, notes: (r.body || "").split("\n").filter(l => /^[-*] /.test(l)).slice(0, 6).map(l => l.slice(2).trim()) })) };
      if (!valid(v)) return failed();
      show(v);
      try { sessionStorage.setItem(key, JSON.stringify(v)); } catch { /* o cache é opcional */ }
    }).catch(failed);
})();
