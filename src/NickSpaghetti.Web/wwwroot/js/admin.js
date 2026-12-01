// @ts-check
(function () {
  /** @returns {string | null} */
  function getCsrfToken() {
    var meta = document.querySelector('meta[name="csrf-token"]');
    return meta ? meta.getAttribute("content") : null;
  }

  document.addEventListener("htmx:config:request", function (evt) {
    var token = getCsrfToken();
    /** @type {CustomEvent} */
    var customEvt = /** @type {CustomEvent} */ (evt);
    if (!token || !customEvt.detail) return;
    var req = customEvt.detail.ctx && customEvt.detail.ctx.request;
    if (req && req.headers) {
      req.headers["RequestVerificationToken"] = token;
    }
  });

  // Delete confirmation modal
  var expectedDeleteTitle = "";

  document.addEventListener("click", function (evt) {
    var target = /** @type {HTMLElement | null} */ (evt.target);
    if (!target) return;

    var openBtn = target.closest("[data-delete-open]");
    if (openBtn) {
      var modal = /** @type {HTMLDialogElement | null} */ (document.getElementById("delete-modal"));
      var form = /** @type {HTMLFormElement | null} */ (document.getElementById("delete-modal-form"));
      var expectedEl = document.getElementById("delete-modal-expected");
      var input = /** @type {HTMLInputElement | null} */ (document.getElementById("delete-modal-input"));
      var submitBtn = /** @type {HTMLButtonElement | null} */ (document.getElementById("delete-modal-submit"));
      if (!modal || !form || !expectedEl || !input || !submitBtn) return;

      var postId = openBtn.getAttribute("data-post-id") || "";
      expectedDeleteTitle = openBtn.getAttribute("data-post-title") || "";

      form.setAttribute("action", "/admin/posts/" + encodeURIComponent(postId) + "/delete");
      expectedEl.textContent = expectedDeleteTitle;
      input.value = "";
      submitBtn.disabled = true;
      modal.showModal();
      input.focus();
      return;
    }

    var cancelBtn = target.closest("[data-delete-cancel]");
    if (cancelBtn) {
      var dlg = /** @type {HTMLDialogElement | null} */ (document.getElementById("delete-modal"));
      if (dlg && dlg.open) dlg.close();
    }
  });

  document.addEventListener("input", function (evt) {
    var target = /** @type {HTMLInputElement | null} */ (evt.target);
    if (target && target.id === "delete-modal-input") {
      var submitBtn = /** @type {HTMLButtonElement | null} */ (document.getElementById("delete-modal-submit"));
      if (!submitBtn) return;
      submitBtn.disabled = target.value !== expectedDeleteTitle;
    }
  });

  // Tag autocomplete + chip picker
  /** @param {HTMLElement} picker */
  function initTagPicker(picker) {
    var hiddenInput = /** @type {HTMLInputElement | null} */ (picker.querySelector("[data-tag-hidden]"));
    var chipsEl = /** @type {HTMLElement | null} */ (picker.querySelector("[data-tag-chips]"));
    var textInput = /** @type {HTMLInputElement | null} */ (picker.querySelector("[data-tag-input]"));
    var suggestionsEl = /** @type {HTMLElement | null} */ (picker.querySelector("[data-tag-suggestions]"));
    var errorEl = /** @type {HTMLElement | null} */ (picker.querySelector("[data-tag-error]"));
    if (!hiddenInput || !chipsEl || !textInput || !suggestionsEl || !errorEl) return;

    var patternStr = picker.getAttribute("data-pattern") || "^[A-Za-z0-9#+_-]{1,48}$";
    var tagRegex = new RegExp(patternStr);
    var existingRaw = picker.getAttribute("data-existing") || "";
    /** @type {string[]} */
    var existingTags = existingRaw ? existingRaw.split(",").map(function (s) { return s.trim(); }).filter(Boolean) : [];
    /** @type {string[]} */
    var selected = (hiddenInput.value || "").split(",").map(function (s) { return s.trim(); }).filter(Boolean);

    /** @param {string} msg */
    function showError(msg) {
      if (!errorEl) return;
      errorEl.textContent = msg;
      errorEl.hidden = !msg;
    }

    function syncHidden() {
      if (!hiddenInput) return;
      hiddenInput.value = selected.join(",");
    }

    function renderChips() {
      if (!chipsEl) return;
      chipsEl.textContent = "";
      selected.forEach(function (tag) {
        var chip = document.createElement("span");
        chip.className = "tag-chip";

        var label = document.createElement("span");
        label.textContent = "#" + tag;
        chip.appendChild(label);

        var removeBtn = document.createElement("button");
        removeBtn.type = "button";
        removeBtn.className = "tag-chip-remove";
        removeBtn.setAttribute("aria-label", "Remove tag " + tag);
        removeBtn.textContent = "\u00d7";
        removeBtn.addEventListener("click", function () {
          selected = selected.filter(function (t) { return t.toLowerCase() !== tag.toLowerCase(); });
          syncHidden();
          renderChips();
          renderSuggestions();
        });

        chip.appendChild(removeBtn);
        chipsEl.appendChild(chip);
      });
    }

    /** @param {string} raw */
    function addTag(raw) {
      var trimmed = raw.trim().replace(/^#+/, "");
      if (!trimmed) return false;
      if (!tagRegex.test(trimmed)) {
        showError("Tags must be 1-48 chars using letters, numbers, #, +, _, or - (no spaces).");
        return false;
      }

      var lower = trimmed.toLowerCase();
      var alreadySelected = selected.some(function (t) { return t.toLowerCase() === lower; });
      if (!alreadySelected) {
        // Prefer canonical casing from existing standard tags if matched.
        var canonical = existingTags.find(function (t) { return t.toLowerCase() === lower; }) || trimmed;
        selected.push(canonical);
        syncHidden();
        renderChips();
      }

      showError("");
      if (textInput) textInput.value = "";
      renderSuggestions();
      return true;
    }

    function renderSuggestions() {
      if (!suggestionsEl || !textInput) return;
      var rawInput = textInput.value.trim();
      var query = rawInput.replace(/^#+/, "");
      var lowerQuery = query.toLowerCase();

      var selectedLower = new Set(selected.map(function (s) { return s.toLowerCase(); }));
      /** @type {string[]} */
      var matches = [];
      var exactExists = selectedLower.has(lowerQuery);
      for (var i = 0; i < existingTags.length; i++) {
        var t = existingTags[i];
        var lt = t.toLowerCase();
        if (lt === lowerQuery) exactExists = true;
        if (matches.length < 8 && !selectedLower.has(lt) && (!lowerQuery || lt.indexOf(lowerQuery) !== -1)) {
          matches.push(t);
        }
      }

      suggestionsEl.textContent = "";
      if (!rawInput && matches.length === 0) {
        suggestionsEl.hidden = true;
        return;
      }

      matches.forEach(function (tag) {
        var btn = document.createElement("button");
        btn.type = "button";
        btn.className = "tag-suggestion-item";
        btn.setAttribute("role", "option");
        btn.textContent = "#" + tag;
        btn.addEventListener("mousedown", function (e) {
          e.preventDefault();
          addTag(tag);
        });
        suggestionsEl.appendChild(btn);
      });

      if (query && !exactExists && tagRegex.test(query)) {
        var createBtn = document.createElement("button");
        createBtn.type = "button";
        createBtn.className = "tag-suggestion-item tag-suggestion-new";
        createBtn.setAttribute("role", "option");
        createBtn.textContent = '+ create "' + query + '"';
        createBtn.addEventListener("mousedown", function (e) {
          e.preventDefault();
          addTag(query);
        });
        suggestionsEl.appendChild(createBtn);
      }

      suggestionsEl.hidden = suggestionsEl.childElementCount === 0;
    }

    textInput.addEventListener("focus", renderSuggestions);
    textInput.addEventListener("input", function () {
      showError("");
      renderSuggestions();
    });

    textInput.addEventListener("blur", function () {
      if (suggestionsEl) suggestionsEl.hidden = true;
    });

    textInput.addEventListener("keydown", function (evt) {
      if (evt.key === "Enter" || evt.key === ",") {
        evt.preventDefault();
        addTag(textInput.value);
      } else if (evt.key === "Backspace" && textInput.value === "" && selected.length > 0) {
        selected.pop();
        syncHidden();
        renderChips();
        renderSuggestions();
      } else if (evt.key === "Escape" && suggestionsEl) {
        suggestionsEl.hidden = true;
      }
    });

    // Commit any remaining typed tag when submitting the parent form.
    var parentForm = picker.closest("form");
    if (parentForm) {
      parentForm.addEventListener("submit", function (evt) {
        if (textInput && textInput.value.trim() !== "") {
          if (!addTag(textInput.value)) {
            evt.preventDefault();
          }
        }
      });
    }

    renderChips();
  }

  /** @param {HTMLElement} uploader */
  function initMediaUploader(uploader) {
    /** @type {HTMLInputElement | null} */
    var fileInput = uploader.querySelector("[data-media-file]");
    /** @type {HTMLInputElement | null} */
    var altInput = uploader.querySelector("[data-media-alt]");
    /** @type {HTMLElement | null} */
    var statusEl = uploader.querySelector("[data-media-status]");
    /** @type {HTMLElement | null} */
    var resultsEl = uploader.querySelector("[data-media-results]");
    if (!fileInput || !resultsEl) return;

    var parentForm = uploader.closest("form");
    /** @type {HTMLTextAreaElement | null} */
    var bodyTextarea = parentForm
      ? parentForm.querySelector("textarea[name='bodyMarkdown'], textarea[name='descriptionMarkdown']")
      : null;
    /** @type {HTMLInputElement | null} */
    var coverInput = parentForm ? parentForm.querySelector("input[name='coverImageUrl']") : null;

    /** @param {string} markdown */
    function insertIntoEditor(markdown) {
      if (!bodyTextarea) return;
      var start = bodyTextarea.selectionStart || bodyTextarea.value.length;
      var end = bodyTextarea.selectionEnd || bodyTextarea.value.length;
      var prefix = start > 0 && bodyTextarea.value[start - 1] !== "\n" ? "\n\n" : "";
      var insertion = prefix + markdown + "\n";
      bodyTextarea.value = bodyTextarea.value.slice(0, start) + insertion + bodyTextarea.value.slice(end);
      bodyTextarea.selectionStart = bodyTextarea.selectionEnd = start + insertion.length;
      bodyTextarea.focus();
      bodyTextarea.dispatchEvent(new Event("input", { bubbles: true }));
    }

    /** @param {{ url: string, markdownSnippet: string }} media */
    function appendResultCard(media) {
      if (!resultsEl) return;
      var row = document.createElement("div");
      row.className = "media-result-item";

      var thumb = document.createElement("img");
      thumb.src = media.url;
      thumb.alt = "";
      thumb.className = "media-thumb";
      thumb.loading = "lazy";

      var mdInput = document.createElement("input");
      mdInput.type = "text";
      mdInput.readOnly = true;
      mdInput.value = media.markdownSnippet;
      mdInput.className = "search-input media-md-input";
      mdInput.setAttribute("aria-label", "Uploaded image Markdown");
      mdInput.addEventListener("focus", function () { mdInput.select(); });

      var copyBtn = document.createElement("button");
      copyBtn.type = "button";
      copyBtn.className = "chip";
      copyBtn.textContent = "copy md";
      copyBtn.addEventListener("click", function () {
        if (navigator.clipboard && navigator.clipboard.writeText) {
          navigator.clipboard.writeText(media.markdownSnippet).then(function () {
            copyBtn.textContent = "copied!";
            window.setTimeout(function () { copyBtn.textContent = "copy md"; }, 1500);
          });
        } else {
          mdInput.select();
          copyBtn.textContent = "selected";
        }
      });

      var insertBtn = document.createElement("button");
      insertBtn.type = "button";
      insertBtn.className = "chip is-active";
      insertBtn.textContent = "insert";
      insertBtn.addEventListener("click", function () {
        insertIntoEditor(media.markdownSnippet);
      });

      row.appendChild(thumb);
      row.appendChild(mdInput);
      row.appendChild(copyBtn);
      row.appendChild(insertBtn);

      if (coverInput) {
        var coverBtn = document.createElement("button");
        coverBtn.type = "button";
        coverBtn.className = "chip";
        coverBtn.textContent = "set cover";
        coverBtn.addEventListener("click", function () {
          if (!coverInput) return;
          coverInput.value = media.url;
          coverBtn.textContent = "cover set!";
          window.setTimeout(function () { coverBtn.textContent = "set cover"; }, 1500);
        });
        row.appendChild(coverBtn);
      }

      resultsEl.prepend(row);
    }

    fileInput.addEventListener("change", function () {
      var file = fileInput && fileInput.files ? fileInput.files[0] : null;
      if (!file) return;

      var formData = new FormData();
      formData.append("file", file);
      if (altInput && altInput.value.trim()) {
        formData.append("alt", altInput.value.trim());
      }

      if (statusEl) statusEl.textContent = "uploading...";

      fetch("/admin/media", {
        method: "POST",
        headers: { "RequestVerificationToken": getCsrfToken() },
        body: formData
      })
        .then(function (res) {
          if (!res.ok) {
            return res.text().then(function (msg) { throw new Error(msg || "Upload failed (" + res.status + ")"); });
          }
          return res.json();
        })
        .then(function (media) {
          appendResultCard(media);
          if (statusEl) statusEl.textContent = "uploaded! copy or insert Markdown below.";
          if (altInput) altInput.value = "";
          if (fileInput) fileInput.value = "";
        })
        .catch(function (err) {
          if (statusEl) statusEl.textContent = err.message || "Upload failed.";
          if (fileInput) fileInput.value = "";
        });
    });
  }

  document.addEventListener("DOMContentLoaded", function () {
    document.querySelectorAll("[data-tag-picker]").forEach(function (el) {
      initTagPicker(/** @type {HTMLElement} */ (el));
    });
    document.querySelectorAll("[data-media-uploader]").forEach(function (el) {
      initMediaUploader(/** @type {HTMLElement} */ (el));
    });
  });
})();
