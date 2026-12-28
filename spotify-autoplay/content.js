// Hanya bekerja kalau alamatnya diberi tanda ?friday=1 oleh Friday.
// Dibaca saat document_start, sebelum Spotify sempat menulis ulang alamatnya.
if (new URLSearchParams(location.search).has("friday")) {
  const started = Date.now();
  const playing = (button) => /^(pause|jeda)/i.test(button.getAttribute("aria-label") || "");
  const firstRow = () => document.querySelector('[data-testid="tracklist-row"]');

  const timer = setInterval(() => {
    const row = firstRow();
    const button = row && row.querySelector("button");
    if (button) {
      clearInterval(timer);
      if (playing(button)) return;
      button.click();
      setTimeout(() => {          // kalau tombolnya tidak mempan, klik dua kali barisnya
        const now = firstRow();
        const again = now && now.querySelector("button");
        if (again && !playing(again)) now.dispatchEvent(new MouseEvent("dblclick", { bubbles: true }));
      }, 2500);
    } else if (Date.now() - started > 20000) {
      clearInterval(timer);
    }
  }, 300);
}
