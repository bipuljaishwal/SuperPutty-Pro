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

// Progressive fallback for browsers without native loading="lazy" on <video>/<audio>
const supportsLazyMedia = Object.hasOwn(HTMLMediaElement.prototype, "loading");
if (!supportsLazyMedia && "IntersectionObserver" in window) {
  const lazyMedia = document.querySelectorAll('video[loading="lazy"], audio[loading="lazy"][controls]');
  const mediaObserver = new IntersectionObserver(
    (entries, observer) => {
      entries.forEach((entry) => {
        if (!entry.isIntersecting) return;
        const media = entry.target;
        if (media.dataset.poster) {
          media.poster = media.dataset.poster;
          delete media.dataset.poster;
        }
        if (media.dataset.preload) {
          media.preload = media.dataset.preload;
          delete media.dataset.preload;
        }
        media.querySelectorAll("source[data-src]").forEach((src) => {
          src.src = src.dataset.src;
          delete src.dataset.src;
        });
        media.load();
        observer.unobserve(media);
      });
    },
    { rootMargin: "200px 0px" }
  );
  lazyMedia.forEach((media) => {
    if (media.hasAttribute("poster")) {
      media.dataset.poster = media.getAttribute("poster");
      media.removeAttribute("poster");
    }
    if (media.hasAttribute("preload") && media.getAttribute("preload") !== "none") {
      media.dataset.preload = media.getAttribute("preload");
    }
    media.preload = "none";
    mediaObserver.observe(media);
  });
}
