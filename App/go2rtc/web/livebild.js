// Zeigt den Strom „kamera“ aus go2rtc. AshtaPrint setzt vorher window.ashtaprint, siehe App/LivebildAnsicht.cs.
'use strict';
const e = window.ashtaprint;
const video = document.getElementById('video'), bild = document.getElementById('bild'), meldung = document.getElementById('meldung');
const stift = bild.getContext('2d', { alpha: false });
const CODECS = ['avc1.640029', 'avc1.64002A', 'avc1.640033', 'hvc1.1.6.L153.B0'];
const OHNE_DATEN_MS = 12000;

let nummer = 0, fehler = 0, letzteDaten = 0, wache = 0, neustart = 0, haltung = null;

function zeige(text) {
  meldung.textContent = text;
  meldung.className = bild.hidden ? '' : 'ueber';
}

// Wie Foto.cs: spiegeln, drehen, verdecken, zuschneiden. Verdeckt und Zuschnitt sind Anteile am gedrehten Bild.
function punkte(b, w, h) {
  const n = 1e-6, klemme = (x, u, o) => Math.min(Math.max(x, u), o);
  const l = klemme(Math.floor(b.X * w + n), 0, w - 1), o = klemme(Math.floor(b.Y * h + n), 0, h - 1);
  const r = klemme(Math.ceil((b.X + b.Breite) * w - n), l + 1, w), u = klemme(Math.ceil((b.Y + b.Hoehe) * h - n), o + 1, h);
  return [l, o, r - l, u - o];
}

function male(quelle, qw, qh) {
  if (!qw || !qh) return;
  const quer = e.viertel % 2 === 1, w = quer ? qh : qw, h = quer ? qw : qh;
  const [x, y, b, t] = e.zuschnitt ? punkte(e.zuschnitt, w, h) : [0, 0, w, h];
  if (bild.width !== b || bild.height !== t) { bild.width = b; bild.height = t; }
  stift.setTransform(1, 0, 0, 1, w / 2 - x, h / 2 - y);
  stift.rotate(e.viertel * Math.PI / 2);
  stift.scale(e.spiegelnH ? -1 : 1, e.spiegelnV ? -1 : 1);
  stift.drawImage(quelle, -qw / 2, -qh / 2, qw, qh);
  stift.setTransform(1, 0, 0, 1, -x, -y);
  stift.fillStyle = '#000';
  for (const v of e.verdeckt) stift.fillRect(...punkte(v, w, h));
  fehler = 0;
  if (bild.hidden || meldung.textContent) { bild.hidden = false; zeige(''); }
}

function deutsch(text) {
  const t = text.toLowerCase();
  if (t.includes('codecs not matched')) return ['Die Kamera sendet ein Videoformat, das hier nicht geht (oft H.265).\nStell in der Kamera H.264 ein oder nimm „In VLC öffnen“ unter „Kameras …“.', true];
  if (/wrong user|user\/pass|unauthorized|\b401\b|\b403\b|forbidden/.test(t))
    return ['Die Kamera verlangt eine Anmeldung oder lehnt Benutzer oder Passwort ab.\nBeides trägst du unter „Kameras …“ ein.', true];
  if (/\b404\b|not found|wrong response on describe/.test(t)) return ['Unter dieser Adresse gibt es kein Livebild. Stimmt der hintere Teil der Adresse?', true];
  if (/no such host|lookup/.test(t)) return ['Der Name der Kamera wurde im Netz nicht gefunden.', false];
  if (/timeout|refused|unreachable|no route|dial/.test(t)) return ['Die Kamera ist nicht erreichbar. Ist sie eingeschaltet und im selben Netz?', false];
  return ['Es kommt gerade kein Livebild an.', false];
}

function gescheitert(meine, text) {
  if (meine !== nummer) return;
  const [klartext, endgueltig] = deutsch(text);
  beenden();
  if (endgueltig) { zeige(klartext); return; }
  const s = Math.min(3 * ++fehler, 15);
  zeige(`${klartext}\nNeuer Versuch in ${s} Sekunden …`);
  neustart = setTimeout(verbinden, s * 1000);
}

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

function verbinden() {
  beenden();
  const meine = nummer;
  if (!meldung.textContent || fehler) zeige('Verbinde mit der Kamera …');
  const ws = new WebSocket(new URL('api/ws?src=kamera', location.href.replace(/^http/, 'ws')));
  ws.binaryType = 'arraybuffer';
  haltung = { ws, url: null };
  let daten = null, art = 'mse';
  letzteDaten = Date.now();
  // Kommt nichts mehr an, ohne dass die Verbindung abbricht, wird neu verbunden.
  wache = setInterval(() => { if (Date.now() - letzteDaten > OHNE_DATEN_MS) gescheitert(meine, ''); }, 2000);

  ws.onopen = () => {
    if (meine !== nummer) return;
    const codecs = CODECS.filter(c => MediaSource.isTypeSupported(`video/mp4; codecs="${c}"`)).join();
    ws.send(JSON.stringify({ type: 'mse', value: codecs }));
  };
  ws.onmessage = m => {
    if (meine !== nummer) return;
    if (typeof m.data !== 'string') { letzteDaten = Date.now(); daten?.(m.data); return; }
    const n = JSON.parse(m.data);
    if (n.type === 'mse') daten = mse(meine, n.value);
    else if (n.type === 'error') {
      // Einfache Webkameras wie die am OctoPi liefern einzelne JPG-Bilder statt eines Videos.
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
  let laeuft = false;
  return async d => {
    if (laeuft) return;   // Zu langsam: lieber Bilder auslassen als hinterherhinken.
    laeuft = true;
    try {
      const b = await createImageBitmap(new Blob([d], { type: 'image/jpeg' }));
      if (meine === nummer) male(b, b.width, b.height);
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
    } catch (x) { gescheitert(meine, ''); }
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
  const naechstes = () => {
    if (meine !== nummer) return;
    male(video, video.videoWidth, video.videoHeight);
    video.requestVideoFrameCallback(naechstes);
  };
  video.requestVideoFrameCallback(naechstes);
  return d => {
    menge += d.byteLength;
    if (menge > 32 * 1024 * 1024) { gescheitert(meine, ''); return; }
    warten.push(d);
    weiter();
  };
}

document.addEventListener('dblclick', () => window.chrome?.webview?.postMessage('doppelklick'));
video.addEventListener('error', () => { if (video.src) gescheitert(nummer, ''); });
zeige('Verbinde mit der Kamera …');
verbinden();
