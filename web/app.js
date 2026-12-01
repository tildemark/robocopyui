(function () {
  "use strict";

  const cfg = window.ROBOCOPYUI_CONFIG || {};

  function applyConfigBindings() {
    // Populate text placeholders like data-cfg="version"
    document.querySelectorAll("[data-cfg]").forEach((el) => {
      const key = el.getAttribute("data-cfg");
      if (key && cfg[key] !== undefined) {
        el.textContent = cfg[key];
      }
    });

    // Populate href bindings like data-cfg-href="microsoftStoreUrl"
    document.querySelectorAll("[data-cfg-href]").forEach((el) => {
      const key = el.getAttribute("data-cfg-href");
      if (key && cfg[key]) {
        el.setAttribute("href", cfg[key]);
      }
    });

    // Populate mailto bindings
    document.querySelectorAll("[data-cfg-mailto]").forEach((el) => {
      if (cfg.contactEmail) {
        el.setAttribute("href", "mailto:" + cfg.contactEmail);
        if (!el.textContent.trim()) {
          el.textContent = cfg.contactEmail;
        }
      }
    });
  }

  function initMobileNav() {
    const toggle = document.getElementById("navToggle");
    const links = document.getElementById("navLinks");
    if (!toggle || !links) return;

    toggle.addEventListener("click", () => {
      const isOpen = links.classList.toggle("open");
      toggle.setAttribute("aria-expanded", String(isOpen));
    });
  }

  function quoteIfNeeded(val) {
    if (!val) return '""';
    return /\s/.test(val) ? '"' + val + '"' : val;
  }

  function initInteractiveSimulator() {
    const driveEl = document.getElementById("simDriveType");
    const threadsEl = document.getElementById("simThreads");
    const progressEl = document.getElementById("simProgress");
    const dryRunEl = document.getElementById("simDryRun");
    const moveDeleteEl = document.getElementById("simMoveDelete");
    const fastDeleteOnlyEl = document.getElementById("simFastDeleteOnly");
    const driveHintEl = document.getElementById("simDriveHint");
    const exclBoxes = document.querySelectorAll(".sim-excl");
    const cmdOutput = document.getElementById("simCmdOutput");
    const copyBtn = document.getElementById("simCopyBtn");
    const modeLabel = document.getElementById("simModeStatus");

    if (!driveEl || !cmdOutput) return;

    function rebuildCommand() {
      const isDeleteOnly = !!(fastDeleteOnlyEl && fastDeleteOnlyEl.checked);
      const isMoveDelete = !!(moveDeleteEl && moveDeleteEl.checked);
      const isMultiThreaded = driveEl.value === "sata" || driveEl.value === "nvme";

      if (threadsEl) {
        threadsEl.disabled = !isMultiThreaded;
      }

      const defaultThreads = driveEl.value === "nvme" ? 32 : 8;
      const t = Math.min(128, Math.max(1, parseInt(threadsEl?.value || String(defaultThreads), 10) || defaultThreads));

      if (driveHintEl) {
        if (driveEl.value === "nvme") {
          driveHintEl.textContent = "Auto-detected: NVMe SSD (C:) — Multi-Threaded, Max Speed (/MT:" + t + ")";
          driveHintEl.style.color = "#6ee7b7";
        } else if (driveEl.value === "sata") {
          driveHintEl.textContent = "Auto-detected: SATA SSD (D:) — Multi-Threaded, Balanced (/MT:" + t + ")";
          driveHintEl.style.color = "#93c5fd";
        } else {
          driveHintEl.textContent = "Auto-detected: HDD / USB (E:) — Single-Threaded, Prevents Thrashing (no /MT)";
          driveHintEl.style.color = "#fcd34d";
        }
      }

      if (isDeleteOnly) {
        const tempDir = '"%TEMP%\\RoboCopyUI_Empty"';
        const target = quoteIfNeeded("D:\\Old-Backups\\huge-folder");
        const parts = ["robocopy", tempDir, target, "/MIR"];
        if (isMultiThreaded) parts.push("/MT:" + t);
        if (dryRunEl && dryRunEl.checked) parts.push("/L");
        parts.push("/R:2", "/W:2", "/NFL", "/NDL", "/NP");
        const cmd = dryRunEl && dryRunEl.checked
          ? "mkdir " + tempDir + " & " + parts.join(" ") + " & rmdir " + tempDir
          : "mkdir " + tempDir + " & " + parts.join(" ") + " & rmdir " + target + " & rmdir " + tempDir;
        cmdOutput.textContent = cmd;
        if (modeLabel) {
          modeLabel.textContent = "Fast Delete Only (/MIR) — Permanently wipes folder in seconds (bypasses Recycle Bin)";
        }
        return;
      }

      const src = "D:\\Media\\Movie-Collection";
      const dst = "E:\\Backups\\Movie-Collection";
      const parts = ["robocopy", quoteIfNeeded(src), quoteIfNeeded(dst), "/E"];

      if (isMoveDelete) {
        parts.push("/MOVE");
      }

      if (isMultiThreaded) {
        parts.push("/MT:" + t);
      }

      if (dryRunEl && dryRunEl.checked) {
        parts.push("/L");
      }

      parts.push("/R:2", "/W:2");

      if (progressEl && progressEl.checked) {
        parts.push("/BYTES", "/NP", "/NDL");
        if (modeLabel) {
          modeLabel.textContent = "64% — 1,420 / 2,210 files (1.2 TB / 1.9 TB)  •  148.5 MB/s — Est. 01:18:14 remaining";
        }
      } else {
        parts.push("/NFL", "/NP");
        if (modeLabel) {
          modeLabel.textContent = "Max Speed Mode (No Pre-Scan)  •  Current Folder: D:\\Media\\Movie-Collection\\4K\\";
        }
      }

      const exclusions = [];
      exclBoxes.forEach((box) => {
        if (box.checked) exclusions.push(box.value);
      });

      if (exclusions.length > 0) {
        parts.push("/XD", ...exclusions);
      }

      cmdOutput.textContent = parts.join(" ");
    }

    driveEl.addEventListener("change", () => {
      if (threadsEl) {
        if (driveEl.value === "sata") threadsEl.value = "8";
        else if (driveEl.value === "nvme") threadsEl.value = "32";
      }
      rebuildCommand();
    });
    if (threadsEl) threadsEl.addEventListener("input", rebuildCommand);
    if (progressEl) progressEl.addEventListener("change", rebuildCommand);
    if (dryRunEl) dryRunEl.addEventListener("change", rebuildCommand);
    if (moveDeleteEl) {
      moveDeleteEl.addEventListener("change", () => {
        if (moveDeleteEl.checked && fastDeleteOnlyEl) fastDeleteOnlyEl.checked = false;
        rebuildCommand();
      });
    }
    if (fastDeleteOnlyEl) {
      fastDeleteOnlyEl.addEventListener("change", () => {
        if (fastDeleteOnlyEl.checked && moveDeleteEl) moveDeleteEl.checked = false;
        rebuildCommand();
      });
    }
    exclBoxes.forEach((box) => box.addEventListener("change", rebuildCommand));

    if (copyBtn) {
      copyBtn.addEventListener("click", async () => {
        try {
          await navigator.clipboard.writeText(cmdOutput.textContent || "");
          const orig = copyBtn.textContent;
          copyBtn.textContent = "Copied!";
          setTimeout(() => {
            copyBtn.textContent = orig;
          }, 1400);
        } catch {
          // Fallback ignored if clipboard permissions are blocked in local file:// mode.
        }
      });
    }

    rebuildCommand();
  }

  document.addEventListener("DOMContentLoaded", () => {
    applyConfigBindings();
    initMobileNav();
    initInteractiveSimulator();
  });
})();
