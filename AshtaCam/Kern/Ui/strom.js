// Livebild in ein <video> oder, bei Kameras mit einzelnen JPG-Bildern, in ein <canvas>. Entspricht dem Livebild in AshtaPrint.
const CODECS = ['avc1.640029', 'avc1.64002A', 'avc1.640033', 'hvc1.1.6.L153.B0'];
const OHNE_DATEN_MS = 12000;

function deutsch(text) {
  const t = text.toLowerCase();
  if (t.includes('codecs not matched')) return ['Dieses Videoformat geht hier nicht (oft H.265). Stell in der Kamera H.264 ein.', true];
  if (/wrong user|user\/pass|unauthorized|\b401\b|\b403\b|forbidden/.test(t)) return ['Benutzername oder Passwort fehlt oder stimmt nicht.', false];
  if (/\b404\b|not found|wrong response on describe/.test(t)) return ['Unter dieser Adresse gibt es kein Livebild.', false];
  if (/timeout|refused|unreachable|no route|dial|lookup|no such host/.test(t)) return ['Das Livebild ist nicht erreichbar.', false];
  return ['Es kommt gerade kein Livebild an.', false];
}

/** Spielt ab, bis die zurückgegebene Funktion aufgerufen wird. melden(text) bekommt '' sobald ein Bild da ist. */
export function spielen(adresse, video, leinwand, melden) {
  let nummer = 0, fehler = 0, letzteDaten = 0, wache = 0, neustart = 0, haltung = null, zu = false, letzter = null;
  const zeige = t => { if (t !== letzter) melden(letzter = t); };

  function beenden() {
    nummer++;
    clearInterval(wache);
    clearTimeout(neustart);
    const h = haltung;
    haltung = null;
    if (h) { h.ws.close(); if (h.url) URL.revokeObjectURL(h.url); }
    video.removeAttribute('src');
    video.load();
  }
  function gescheitert(meine, text) {
    if (meine !== nummer) return;
    const [klartext, endgueltig] = deutsch(text);
    beenden();
    zeige(klartext);
    if (!endgueltig) neustart = setTimeout(verbinden, Math.min(3 * ++fehler, 15) * 1000);
  }
  function bildDa(alsLeinwand) {
    fehler = 0;
    leinwand.hidden = !alsLeinwand;
    video.hidden = alsLeinwand;
    zeige('');
  }

  function verbinden() {
    beenden();
    if (zu) return;
    const meine = nummer;
    if (letzter === null) zeige('Verbinde …');
    const ws = new WebSocket(adresse);
    ws.binaryType = 'arraybuffer';
    haltung = { ws, url: null };
    let daten = null, art = 'mse';
    letzteDaten = Date.now();
    // Kommt nichts mehr an, ohne dass die Verbindung abbricht, wird neu verbunden.
    wache = setInterval(() => { if (Date.now() - letzteDaten > OHNE_DATEN_MS) gescheitert(meine, ''); }, 2000);
    ws.onopen = () => {
      if (meine === nummer) ws.send(JSON.stringify({ type: 'mse', value: CODECS.filter(c => MediaSource.isTypeSupported(`video/mp4; codecs="${c}"`)).join() }));
    };
    ws.onmessage = m => {
      if (meine !== nummer) return;
      if (typeof m.data !== 'string') { letzteDaten = Date.now(); daten?.(m.data); return; }
      const n = JSON.parse(m.data);
      if (n.type === 'mse') daten = mse(meine, n.value);
      else if (n.type === 'error') {
        if (art === 'mse' && /codecs not matched/i.test(n.value) && /jpeg/i.test(n.value)) {
          art = 'mjpeg';
          daten = mjpeg(meine);
          ws.send(JSON.stringify({ type: 'mjpeg' }));
        } else gescheitert(meine, String(n.value));
      }
    };
    ws.onclose = () => gescheitert(meine, '');
  }

  function mjpeg(meine) {
    const stift = leinwand.getContext('2d', { alpha: false });
    let laeuft = false;
    return async d => {
      if (laeuft) return;   // Zu langsam: lieber Bilder auslassen als hinterherhinken.
      laeuft = true;
      try {
        const b = await createImageBitmap(new Blob([d], { type: 'image/jpeg' }));
        if (meine === nummer) {
          if (leinwand.width !== b.width || leinwand.height !== b.height) { leinwand.width = b.width; leinwand.height = b.height; }
          stift.drawImage(b, 0, 0);
          bildDa(true);
        }
        b.close();
      } catch { /* ein kaputtes Einzelbild */ }
      laeuft = false;
    };
  }

  function mse(meine, typ) {
    const quelle = new MediaSource(), warten = [];
    let puffer = null, menge = 0;
    haltung.url = video.src = URL.createObjectURL(quelle);
    function weiter() {
      if (meine !== nummer || !puffer || puffer.updating) return;
      try {
        const g = puffer.buffered;
        if (g.length) {
          const anfang = g.start(0), ende = g.end(g.length - 1);
          // Nah am Jetzt bleiben, etwa nach Ruhezustand oder kurzem Aussetzer.
          if (ende - video.currentTime > 2 || video.currentTime < anfang) video.currentTime = Math.max(anfang, ende - 0.3);
          if (video.currentTime - anfang > 20) { puffer.remove(anfang, video.currentTime - 8); return; }
        }
        if (warten.length) { const d = warten.shift(); menge -= d.byteLength; puffer.appendBuffer(d); }
      } catch { gescheitert(meine, ''); }
    }
    quelle.addEventListener('sourceopen', () => {
      if (meine !== nummer) return;
      try {
        puffer = quelle.addSourceBuffer(typ);
        puffer.mode = 'segments';
        puffer.addEventListener('updateend', weiter);
        weiter();
      } catch { gescheitert(meine, 'codecs not matched'); }
    }, { once: true });
    video.play().catch(() => { });
    video.requestVideoFrameCallback(() => { if (meine === nummer) bildDa(false); });
    return d => {
      menge += d.byteLength;
      if (menge > 32 * 1024 * 1024) { gescheitert(meine, ''); return; }
      warten.push(d);
      weiter();
    };
  }

  const beiFehler = () => { if (video.src) gescheitert(nummer, ''); };
  video.addEventListener('error', beiFehler);
  verbinden();
  return () => { zu = true; beenden(); video.removeEventListener('error', beiFehler); };
}

/** Webcam an diesem PC. Die Kennung wechselt bei jedem Start, darum wird sie am Namen erkannt. */
export function webcam(name, video, melden) {
  let zu = false, strom = null, neu = 0;
  async function los() {
    try {
      const g = (await webcams()).find(x => x.label === name);
      if (zu) return;
      if (!g) throw new DOMException('', 'NotFoundError');
      strom = await navigator.mediaDevices.getUserMedia({ video: { deviceId: { exact: g.deviceId }, width: { ideal: 1280 } } });
      if (zu) { strom.getTracks().forEach(t => t.stop()); return; }
      strom.getTracks()[0].onended = () => { if (!zu) { melden('Die Webcam ist weg. Steckt sie noch?'); neu = setTimeout(los, 5000); } };
      video.srcObject = strom;
      await video.play();
      melden('');
    } catch (x) {
      if (zu) return;
      melden(x.name === 'NotFoundError' ? 'Die Webcam ist nicht angeschlossen.' : x.name === 'NotAllowedError' ? 'Windows erlaubt den Zugriff auf die Webcam nicht.' : 'Die Webcam ist belegt. Nutzt sie ein anderes Programm?');
      neu = setTimeout(los, 10000);
    }
  }
  melden('Verbinde …');
  los();
  return () => { zu = true; clearTimeout(neu); strom?.getTracks().forEach(t => t.stop()); video.srcObject = null; };
}

let gefragt = null;
/** Namen gibt der Browser erst heraus, wenn die Webcam einmal benutzt werden durfte. */
export async function webcams() {
  const lesen = async () => (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === 'videoinput');
  let l = await lesen();
  if (l.length && l.every(d => !d.label)) {
    gefragt ??= navigator.mediaDevices.getUserMedia({ video: true }).then(s => s.getTracks().forEach(t => t.stop())).finally(() => { gefragt = null; });
    await gefragt;
    l = await lesen();
  }
  return l;
}
