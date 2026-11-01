let readerModule;
async function makeReader() {
  if (!readerModule) readerModule = import('./vendor/zxing-browser.min.js').catch(error => { readerModule = null; throw error; });
  await readerModule;
  return new globalThis.ZXingBrowser.BrowserMultiFormatOneDReader(undefined, { delayBetweenScanAttempts: 200, delayBetweenScanSuccess: 500 });
}

export class BarcodeCamera {
  generation = 0;
  stream = null;
  controls = null;
  timer = null;
  video = null;
  onStop = null;

  stop() {
    this.generation++;
    clearTimeout(this.timer); this.timer = null;
    const controls = this.controls; this.controls = null;
    try { const result = controls?.stop(); result?.catch?.(() => {}); } catch { /* Tracks are released below even if the decoder fails. */ }
    this.stream?.getTracks().forEach(track => track.stop()); this.stream = null;
    if (this.video) { this.video.pause(); this.video.srcObject = null; this.video = null; }
    const stopped = this.onStop; this.onStop = null; stopped?.();
  }

  async start(video, { isCurrent, onCode, onStatus, onStop }) {
    this.stop();
    if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia) {
      onStatus('Kamera bu adreste kullanılamıyor. HTTPS adresinde veya bu bilgisayarda localhost üzerinden açın; barkodu elle de girebilirsiniz.');
      return;
    }
    const generation = this.generation;
    const current = () => generation === this.generation && isCurrent() && !document.hidden;
    this.onStop = onStop;
    this.video = video;
    this.timer = setTimeout(() => { if (current()) { this.stop(); onStatus('Kamera süresi doldu. Yeniden açabilir veya barkodu elle girebilirsiniz.'); } }, 45000);
    onStatus('Kamera hazırlanıyor; istenirse kamera izni verin.');
    try {
      const reader = await makeReader(); if (!current()) return;
      const stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 720 } } });
      if (!current()) { stream.getTracks().forEach(track => track.stop()); return; }
      this.stream = stream; video.srcObject = stream;
      stream.getVideoTracks().forEach(track => track.addEventListener('ended', () => {
        if (current()) { this.stop(); onStatus('Kamera bağlantısı kapandı. Yeniden açabilir veya barkodu elle girebilirsiniz.'); }
      }, { once: true }));
      await video.play(); if (!current()) return;
      onStatus('Barkodun tamamını kameraya gösterin. Okuma sonrası kamera kapanır.');
      const controls = await reader.decodeFromVideoElement(video, (result, _error, scanControls) => {
        if (!result || !current()) return;
        scanControls.stop();
        const code = result.getText(); this.stop(); onCode(code);
      });
      if (!current()) controls.stop(); else this.controls = controls;
    } catch (error) {
      if (!current()) return;
      this.stop();
      const messages = {
        NotAllowedError: 'Kamera izni verilmedi. Tarayıcı ayarlarından izin verip tekrar deneyin veya barkodu elle girin.',
        NotFoundError: 'Kamera bulunamadı. Barkodu elle girebilir veya okuyucu kullanabilirsiniz.',
        NotReadableError: 'Kamera açılamadı. Başka bir uygulama kullanıyorsa kapatıp tekrar deneyin.',
        OverconstrainedError: 'Kamera bu görüntü ayarlarını desteklemiyor. Barkodu elle girebilirsiniz.'
      };
      onStatus(messages[error.name] || 'Kamera başlatılamadı. Tekrar deneyebilir veya barkodu elle girebilirsiniz.');
    }
  }
}
