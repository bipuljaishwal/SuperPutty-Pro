document.documentElement.classList.add("js");

const header = document.querySelector("[data-header]");
const nav = document.querySelector("[data-nav]");
const navToggle = document.querySelector("[data-nav-toggle]");

function setNavigation(open) {
  if (!nav || !navToggle) return;
  nav.classList.toggle("open", open);
  header?.classList.toggle("menu-open", open);
  navToggle.setAttribute("aria-expanded", String(open));
  document.body.classList.toggle("nav-open", open);
}

navToggle?.addEventListener("click", () => {
  setNavigation(navToggle.getAttribute("aria-expanded") !== "true");
});

nav?.querySelectorAll("a").forEach((link) => {
  link.addEventListener("click", () => setNavigation(false));
});

document.addEventListener("keydown", (event) => {
  if (event.key === "Escape") setNavigation(false);
});

function updateHeader() {
  header?.classList.toggle("scrolled", window.scrollY > 16);
}

updateHeader();
window.addEventListener("scroll", updateHeader, { passive: true });

const revealTargets = document.querySelectorAll("[data-reveal]");
if ("IntersectionObserver" in window && !window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
  revealTargets.forEach((target) => {
    if (target.getBoundingClientRect().top < window.innerHeight + 120) {
      target.classList.add("revealed");
    } else {
      target.classList.add("reveal-pending");
    }
  });
  const revealObserver = new IntersectionObserver(
    (entries, observer) => {
      entries.forEach((entry) => {
        if (!entry.isIntersecting) return;
        entry.target.classList.remove("reveal-pending");
        entry.target.classList.add("revealed");
        observer.unobserve(entry.target);
      });
    },
    { rootMargin: "0px 0px -8% 0px", threshold: 0.12 }
  );
  revealTargets.forEach((target) => {
    if (!target.classList.contains("revealed")) {
      revealObserver.observe(target);
    }
  });
} else {
  revealTargets.forEach((target) => target.classList.add("revealed"));
}

document.querySelectorAll("[data-year]").forEach((node) => {
  node.textContent = String(new Date().getFullYear());
});


// Interactive screenshot gallery switcher
document.querySelectorAll("[data-gallery]").forEach((gallery) => {
  const mainImg = gallery.querySelector("[data-gallery-main]");
  const caption = gallery.querySelector("[data-gallery-caption]");
  const thumbs = Array.from(gallery.querySelectorAll(".gallery-thumb"));
  if (!mainImg || !thumbs.length) return;

  thumbs.forEach((btn) => {
    btn.addEventListener("click", () => {
      const nextSrc = btn.dataset.src;
      if (!nextSrc) return;
      mainImg.src = nextSrc;
      mainImg.alt = btn.dataset.alt || "";
      if (btn.dataset.w) mainImg.width = Number(btn.dataset.w);
      if (btn.dataset.h) mainImg.height = Number(btn.dataset.h);
      if (caption) caption.textContent = btn.dataset.caption || "";
      thumbs.forEach((t) => {
        const active = t === btn;
        t.classList.toggle("active", active);
        t.setAttribute("aria-pressed", String(active));
      });
    });
  });
});

// Click-to-load privacy-enhanced YouTube embed (zero third-party requests until user clicks Play)
document.querySelectorAll("[data-yt-id]").forEach((facade) => {
  const playBtn = facade.querySelector(".yt-play-btn");
  if (!playBtn) return;
  playBtn.addEventListener("click", () => {
    const id = facade.dataset.ytId;
    if (!id) return;
    const iframe = document.createElement("iframe");
    iframe.setAttribute("referrerpolicy", "strict-origin-when-cross-origin");
    iframe.referrerPolicy = "strict-origin-when-cross-origin";
    iframe.title = facade.dataset.ytTitle || "YouTube video player";
    iframe.allow = "accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share";
    iframe.allowFullscreen = true;
    const originParam = /^https?:$/i.test(window.location.protocol)
      ? `&origin=${encodeURIComponent(window.location.origin)}`
      : "";
    iframe.src = `https://www.youtube-nocookie.com/embed/${encodeURIComponent(id)}?autoplay=1&rel=0${originParam}`;
    facade.replaceChildren(iframe);
  });
});
