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

  /**
   * @param {string} message
   * @param {number | null} status
   * @returns {void}
   */
  function reportClientError(message, status) {
    fetch("/admin/ui/client-errors", {
      method: "POST",
      credentials: "same-origin",
      redirect: "manual",
      keepalive: true,
      headers: {
        "Content-Type": "application/json",
        "X-Requested-With": "fetch",
      },
      body: JSON.stringify({
        source: "admin-edit",
        path: window.location.pathname,
        message: message,
        status: status,
      }),
    }).catch(function () {
      // Origin unreachable; nothing further can be delivered.
    });
  }

  /** @returns {void} */
  function mountEditButton() {
    if (!hasAdminHintCookie()) return;

    var postSlot = document.querySelector("[data-edit-post-slug]");
    var projectSlot = postSlot ? null : document.querySelector("[data-edit-project-slug]");
    var slot = postSlot || projectSlot;
    if (!slot) return;

    var isPost = Boolean(postSlot);
    var slug = slot.getAttribute(isPost ? "data-edit-post-slug" : "data-edit-project-slug");
    if (!slug) return;

    var routeSegment = isPost ? "posts" : "projects";
    var label = isPost ? "Edit this post" : "Edit this project";
    var url = "/admin/ui/" + routeSegment + "/" + encodeURIComponent(slug) + "/edit-link";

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
        if (!response.ok) {
          if (response.status !== 404) {
            reportClientError("Unexpected HTTP status fetching edit link.", response.status);
          }
          return null;
        }
        return response.json();
      })
      .then(function (data) {
        if (!data) return;
        if (
          !Object.hasOwn(data, "id") ||
          typeof data.id !== "string" ||
          !isSafeId(data.id)
        ) {
          reportClientError("Edit link response contained an invalid id.", 200);
          return;
        }

        var editUrl = "/admin/" + routeSegment + "/" + encodeURIComponent(data.id) + "/edit";

        var link = document.createElement("a");
        link.className = "article-edit-btn";
        link.setAttribute("href", editUrl);
        link.setAttribute("aria-label", label);
        link.textContent = "edit";

        slot.replaceChildren(link);
      })
      .catch(function (err) {
        if (err && err.name === "AbortError") return;
        var detail =
          err && typeof err.message === "string" && err.message.length > 0
            ? err.message
            : "Edit link fetch failed.";
        reportClientError(detail, null);
      });
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", mountEditButton);
  } else {
    mountEditButton();
  }
})();
