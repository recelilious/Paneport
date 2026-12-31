// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The first visit opens the page in the browser's language. After that the visitor's own choice counts.
{
  const key = "paneport-language";
  let chosen = null;
  try { chosen = localStorage.getItem(key); } catch { /* Storage may be blocked. */ }
  const wanted = chosen ?? (navigator.language.toLowerCase().startsWith("zh") ? "zh" : "en");
  const link = document.querySelector("link[rel=alternate][hreflang=zh]");
  // Only the English page moves on: a link to the Chinese page was sent on purpose. Who comes from another page of the
  // site has chosen already, also where the browser keeps no choice.
  const inside = document.referrer.startsWith(new URL(".", location).href);
  if (link && wanted === "zh" && !inside) location.replace(link.getAttribute("href") + location.hash);
  // The phones on the home page come in once a visit, not each time that the page opens again (site.css).
  else try {
    if (!sessionStorage.getItem("paneport-seen")) document.documentElement.dataset.fresh = "";
    sessionStorage.setItem("paneport-seen", "yes");
  } catch { /* As above. */ }

  addEventListener("click", (event) => {
    const language = event.target.closest?.("[data-language]")?.dataset.language;
    if (language) try { localStorage.setItem(key, language); } catch { /* As above. */ }
  });

  addEventListener("DOMContentLoaded", () => {
    // GitHub deletes a test build after some weeks. Its button then says so instead of leading nowhere.
    for (const download of document.querySelectorAll("[data-until]")) {
      if (new Date(download.dataset.until) > new Date()) continue;
      const gone = document.createElement("span");
      gone.className = "gone";
      gone.textContent = download.dataset.expired;
      download.querySelector(".button").replaceWith(gone);
    }

    // On a phone the row of pages may be wider than the screen: the current one is in sight.
    const pages = document.querySelector(".bar .pages");
    const current = pages.querySelector("[aria-current]");
    if (current) pages.scrollLeft = current.offsetLeft - (pages.clientWidth - current.offsetWidth) / 2;
  });

  // An answer unfolds, so that the questions below it do not jump. A second tap turns it round from where it stands.
  const still = matchMedia("(prefers-reduced-motion: reduce)");
  const folds = new WeakMap();
  addEventListener("click", (event) => {
    const question = event.target.closest?.("summary")?.parentElement;
    if (!question || still.matches) return;
    event.preventDefault();
    const height = () => `${question.getBoundingClientRect().height}px`;
    const opens = !question.open || question.hasAttribute("data-closing");
    const from = height();
    folds.get(question)?.cancel();
    question.open = opens;
    const to = height();
    question.open = true;
    question.toggleAttribute("data-closing", !opens);
    const fold = question.animate({ height: [from, to] }, { duration: opens ? 250 : 200, easing: "cubic-bezier(.2, 0, 0, 1)" });
    folds.set(question, fold);
    fold.onfinish = () => {
      question.open = opens;
      question.removeAttribute("data-closing");
    };
  });

  // Between the stream and the page of one post, that post moves from its old place to its new one.
  const nameOf = (address) => new URL(address, location).pathname.split("/").pop().replace(/(_zh_CN)?\.html$/, "");
  const postOf = (address) => document.querySelector(`article[id="${CSS.escape(nameOf(address))}"]`);
  const follow = (event, other) => {
    if (!event.viewTransition || !other) return;
    const post = postOf(other) ?? (/^(index|older-\d+)?$/.test(nameOf(other)) ? postOf(location) : null);
    if (!post) return;
    const settle = () => { post.style.viewTransitionName = ""; };
    post.style.viewTransitionName = "post";
    event.viewTransition.finished.then(settle, settle);
    // A page that nobody sees skips the motion, which is no fault.
    event.viewTransition.ready.catch(() => {});
  };
  addEventListener("pageswap", (event) => follow(event, event.activation?.entry?.url));
  addEventListener("pagereveal", (event) => follow(event, globalThis.navigation?.activation?.from?.url ?? document.referrer));
}
