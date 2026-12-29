const LAYOUT_KEY = 'me-copilot-layout';
const WIDTH_KEY = 'me-copilot-docked-width';
const MIN_DOCKED_WIDTH = 320;
const MAX_DOCKED_WIDTH = 720;

function clampDockedWidth(rawWidth) {
  const maxForViewport = Math.max(MIN_DOCKED_WIDTH, Math.min(MAX_DOCKED_WIDTH, Math.floor(window.innerWidth * 0.6)));
  return Math.round(Math.max(MIN_DOCKED_WIDTH, Math.min(maxForViewport, rawWidth)));
}

function applyDockedWidth(widthPx, persist) {
  const clamped = clampDockedWidth(widthPx);
  document.documentElement.style.setProperty('--copilot-docked-w', `${clamped}px`);
  if (persist) {
    try {
      localStorage.setItem(WIDTH_KEY, String(clamped));
    } catch {
      // Storage unavailable; live width still applies.
    }
  }
  return clamped;
}

function resetDockedWidth() {
  document.documentElement.style.removeProperty('--copilot-docked-w');
  try {
    localStorage.removeItem(WIDTH_KEY);
  } catch {
    // Ignore storage errors.
  }
}

function restoreDockedWidth() {
  try {
    const raw = localStorage.getItem(WIDTH_KEY);
    if (!raw) {
      return;
    }
    const parsed = Number.parseInt(raw, 10);
    if (Number.isFinite(parsed) && parsed >= MIN_DOCKED_WIDTH) {
      applyDockedWidth(parsed, false);
    }
  } catch {
    // Ignore storage errors.
  }
}

export function getLayoutPreference() {
  try {
    const value = localStorage.getItem(LAYOUT_KEY);
    return value === 'docked' ? 'docked' : 'compact';
  } catch {
    return 'compact';
  }
}

export function setLayoutPreference(mode) {
  const normalized = mode === 'docked' ? 'docked' : 'compact';
  try {
    localStorage.setItem(LAYOUT_KEY, normalized);
  } catch {
    // Storage can be unavailable (private mode); the in-memory layout still applies.
  }
  return normalized;
}

export async function copyText(text) {
  const value = text ?? '';
  if (navigator.clipboard && navigator.clipboard.writeText) {
    try {
      await navigator.clipboard.writeText(value);
      return true;
    } catch {
      // Fall through to the legacy textarea copy path.
    }
  }
  const textarea = document.createElement('textarea');
  textarea.value = value;
  textarea.setAttribute('readonly', 'readonly');
  textarea.style.position = 'fixed';
  textarea.style.opacity = '0';
  document.body.appendChild(textarea);
  textarea.select();
  let ok = false;
  try {
    ok = document.execCommand('copy');
  } catch {
    ok = false;
  }
  textarea.remove();
  return ok;
}

export function downloadTextFile(fileName, content, mimeType) {
  const type = mimeType || 'text/markdown;charset=utf-8';
  const blob = new Blob([content ?? ''], { type });
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName || 'download.md';
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
  return true;
}

export function scrollToBottom(elementId) {
  const element = document.getElementById(elementId || 'copilot-messages');
  if (element) {
    element.scrollTop = element.scrollHeight;
  }
}

export function attachDelegatedHandlers() {
  if (typeof window === 'undefined') {
    return;
  }
  restoreDockedWidth();
  if (window.__meCopilotDelegatedV2) {
    return;
  }
  window.__meCopilotDelegatedV2 = true;

  if (!window.__meCopilotDelegated) {
    window.__meCopilotDelegated = true;
    document.addEventListener('click', async (event) => {
      const target = event.target;
      const button = target && target.closest ? target.closest('.copilot-copy-btn') : null;
      if (!button) {
        return;
      }
      const text = button.getAttribute('data-copilot-copy') || '';
      const copiedLabel = button.getAttribute('data-copied-label') || button.textContent;
      const original = button.getAttribute('data-original-label') || button.textContent;
      button.setAttribute('data-original-label', original);
      try {
        await copyText(text);
        button.textContent = copiedLabel;
        setTimeout(() => {
          button.textContent = original;
        }, 1400);
      } catch {
        // Copy failures are non-fatal.
      }
    });
  }

  // Drag-to-resize docked Copilot panel (RTL + LTR aware, updates --copilot-docked-w at 60fps).
  let activeHandle = null;
  let activePointerId = null;

  const isHandleRtl = (handle) => {
    const target = (handle && handle.closest && handle.closest('.copilot-shell'))
      || handle
      || document.documentElement;
    return getComputedStyle(target).direction === 'rtl';
  };

  const stopResize = (persist) => {
    if (!activeHandle) {
      return;
    }
    const current = document.documentElement.style.getPropertyValue('--copilot-docked-w');
    if (persist && current) {
      const parsed = Number.parseInt(current, 10);
      if (Number.isFinite(parsed)) {
        applyDockedWidth(parsed, true);
      }
    }
    activeHandle.classList.remove('is-dragging');
    if (activePointerId !== null && activeHandle.releasePointerCapture) {
      try {
        activeHandle.releasePointerCapture(activePointerId);
      } catch {
        // Ignore if capture already released.
      }
    }
    activeHandle = null;
    activePointerId = null;
    document.documentElement.classList.remove('copilot-resizing');
  };

  document.addEventListener('dragstart', (event) => {
    const target = event.target;
    if (activeHandle || (target && target.closest && target.closest('[data-copilot-resize]'))) {
      event.preventDefault();
    }
  });

  document.addEventListener('pointerdown', (event) => {
    if (event.button !== 0 || window.innerWidth < 1024) {
      return;
    }
    const target = event.target;
    const handle = target && target.closest ? target.closest('[data-copilot-resize]') : null;
    if (!handle) {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    const selection = window.getSelection ? window.getSelection() : null;
    if (selection && selection.removeAllRanges) {
      selection.removeAllRanges();
    }
    activeHandle = handle;
    activePointerId = event.pointerId;
    handle.classList.add('is-dragging');
    document.documentElement.classList.add('copilot-resizing');
    if (handle.setPointerCapture) {
      try {
        handle.setPointerCapture(event.pointerId);
      } catch {
        // Fallback to window-level listeners.
      }
    }
  }, true);

  window.addEventListener('pointermove', (event) => {
    if (!activeHandle) {
      return;
    }
    event.preventDefault();
    const rawWidth = isHandleRtl(activeHandle) ? event.clientX : window.innerWidth - event.clientX;
    applyDockedWidth(rawWidth, false);
  });

  window.addEventListener('pointerup', () => stopResize(true));
  window.addEventListener('pointercancel', () => stopResize(false));
  window.addEventListener('blur', () => stopResize(true));

  document.addEventListener('dblclick', (event) => {
    const target = event.target;
    const handle = target && target.closest ? target.closest('[data-copilot-resize]') : null;
    if (!handle) {
      return;
    }
    event.preventDefault();
    resetDockedWidth();
  });

  document.addEventListener('keydown', (event) => {
    const target = event.target;
    const handle = target && target.closest ? target.closest('[data-copilot-resize]') : null;
    if (!handle) {
      return;
    }
    if (event.key === 'Home') {
      event.preventDefault();
      resetDockedWidth();
      return;
    }
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') {
      return;
    }
    event.preventDefault();
    const shell = handle.closest('.copilot-shell');
    const currentWidth = shell ? shell.getBoundingClientRect().width : 420;
    const isRtl = isHandleRtl(handle);
    const delta = event.key === 'ArrowRight' ? (isRtl ? 24 : -24) : (isRtl ? -24 : 24);
    applyDockedWidth(currentWidth + delta, true);
  });

  window.addEventListener('resize', () => {
    const current = document.documentElement.style.getPropertyValue('--copilot-docked-w');
    if (!current) {
      return;
    }
    const parsed = Number.parseInt(current, 10);
    if (Number.isFinite(parsed)) {
      applyDockedWidth(parsed, false);
    }
  });
}
