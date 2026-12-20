// @ts-check
(function () {
  var COOKIE_NAME =
    window.location.protocol === "https:" ? "__Host-ns_admin_ui" : "ns_admin_ui";

  /** @returns {boolean} */
  function hasAdminHintCookie() {
    var pairs = document.cookie.split(";");
    for (var i = 0; i < pairs.length; i++) {
      var part = pairs[i].trim();
      if (part === COOKIE_NAME + "=1") {
        return true;
      }
    }
    return false;
  }

  /** @returns {void} */
  function clearAdminHintCookie() {
    var secure = window.location.protocol === "https:" ? "; Secure" : "";
    document.cookie = COOKIE_NAME + "=; Path=/; Max-Age=0; SameSite=Lax" + secure;
  }

  /**
   * @param {string} value
   * @returns {boolean}
   */
  function isSafeId(value) {
    if (value.length === 0 || value.length > 64) return false;
    for (var i = 0; i < value.length; i++) {
      var ch = value[i];
      var isDigit = ch >= "0" && ch <= "9";
      var isUpper = ch >= "A" && ch <= "Z";
      var isLower = ch >= "a" && ch <= "z";
      var isDashOrUnderscore = ch === "-" || ch === "_";
      if (!isDigit && !isUpper && !isLower && !isDashOrUnderscore) {
        return false;
      }
    }
    return true;
  }

  /** @returns {void} */
  function mountEditButton() {
    var slot = document.querySelector("[data-admin-edit-kind][data-admin-edit-slug]");
    if (!slot) return;
    if (!hasAdminHintCookie()) return;

    var kind = slot.getAttribute("data-admin-edit-kind");
    var slug = slot.getAttribute("data-admin-edit-slug");
    if ((kind !== "post" && kind !== "project") || !slug) return;

    var segment = kind === "post" ? "posts" : "projects";
    var url =
      "/admin/ui/edit-link?kind=" +
      encodeURIComponent(kind) +
      "&slug=" +
      encodeURIComponent(slug);

    fetch(url, {
      method: "GET",
      credentials: "same-origin",
      redirect: "manual",
      headers: { Accept: "application/json" },
    })
      .then(function (response) {
        if (
          response.type === "opaqueredirect" ||
          response.status === 401 ||
          response.status === 403
        ) {
          clearAdminHintCookie();
          return null;
        }
        if (!response.ok) return null;
        return response.json();
      })
      .then(function (data) {
        if (
          !data ||
          !Object.hasOwn(data, "id") ||
          typeof data.id !== "string" ||
          !isSafeId(data.id)
        ) {
          return;
        }

        var editUrl = "/admin/" + segment + "/" + encodeURIComponent(data.id) + "/edit";

        var link = document.createElement("a");
        link.className = "article-edit-btn";
        link.setAttribute("href", editUrl);
        link.setAttribute("aria-label", "Edit this " + kind);
        link.textContent = "edit";

        slot.replaceChildren(link);
      })
      .catch(function () {
        // Silently ignore network errors on public pages.
      });
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", mountEditButton);
  } else {
    mountEditButton();
  }
})();
