/*
 * Gebeta GPS: puts the brand row (Gebeta GPS, and a link back to Gebeta) at the top of every menu of the GPS server's pages.
 * Traccar's web app redraws its pages as people move around, so the row is put back whenever a menu appears without it.
 * window.gebetaGps = { name, home } comes from the server's customHead setting, which Gebeta writes when it starts.
 */
(function () {
  var config = window.gebetaGps || {};
  var name = config.name || "Gebeta GPS";
  var amharic = (navigator.language || "").toLowerCase().indexOf("am") === 0;

  function brandRow() {
    var row = document.createElement(config.home ? "div" : "a");
    row.className = "ggps-brand";
    if (!config.home) row.href = "./";
    var logo = document.createElement("img");
    logo.src = "logo.svg";
    logo.alt = "";
    var title = document.createElement("div");
    title.className = "ggps-name";
    var space = name.lastIndexOf(" ");
    title.textContent = space > 0 ? name.slice(0, space) : name;
    if (space > 0) {
      var rest = document.createElement("span");
      rest.textContent = name.slice(space + 1);
      title.appendChild(rest);
    }
    row.appendChild(logo);
    row.appendChild(title);
    if (config.home) {
      var home = document.createElement("a");
      home.className = "ggps-home";
      home.href = config.home;
      home.textContent = amharic ? "← ወደ ገበታ" : "← Gebeta";
      home.title = amharic ? "ወደ ገበታ ኢአርፒ ተመለስ" : "Back to Gebeta ERP";
      row.appendChild(home);
    }
    return row;
  }

  function place() {
    // The Settings and Reports menus, docked or slid in.
    document.querySelectorAll(".MuiDrawer-paper").forEach(function (paper) {
      if (!paper.querySelector(":scope > .MuiList-root, :scope > .MuiToolbar-root")) return; // a drawer that is not a menu
      if (paper.firstElementChild && paper.firstElementChild.classList.contains("ggps-brand")) return;
      paper.insertBefore(brandRow(), paper.firstChild);
    });
    // The map page's panel of vehicles.
    document.querySelectorAll('[class$="-sidebar"]').forEach(function (panel) {
      if (!panel.querySelector(':scope > [class*="-header"]')) return;
      if (panel.firstElementChild && panel.firstElementChild.classList.contains("ggps-brand")) return;
      panel.insertBefore(brandRow(), panel.firstChild);
    });
  }

  var queued = false;
  new MutationObserver(function () {
    if (queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; place(); });
  }).observe(document.documentElement, { childList: true, subtree: true });
  document.addEventListener("DOMContentLoaded", place);
})();
