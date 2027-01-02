import { html, render, useState, useEffect, useRef } from './preact-htm.js';
import { spielen, webcam, webcams } from './strom.js';

const PFAD = { an: 'M12 3v9M6.3 7.2a8 8 0 1 0 11.4 0', ir: 'M20 14.5A8.5 8.5 0 1 1 9.5 4a7 7 0 0 0 10.5 10.5z', led: 'M9 18h6M10 21h4M8 14.5a6 6 0 1 1 8 0c-.7.7-1 1.5-1 2.5H9c0-1-.3-1.8-1-2.5z' };
const LANG = { an: 'Kamera', ir: 'Nachtsicht', led: 'Status-LED' };
const REGLER = [['an', 'Kamera eingeschaltet'], ['ir', 'Nachtsicht (Infrarot)'], ['led', 'Status-LED'], ['dreh', 'Bild auf den Kopf drehen'], ['bewegt', 'Nur bei Bewegung aufnehmen'], ['ger', 'Geräusche erkennen'], ['baby', 'Babyschreien erkennen']];
const STUFEN = [['low', 'Niedrig'], ['medium', 'Mittel'], ['high', 'Hoch']];
const ZONEN = ['Deutschland, Österreich, Schweiz', 'Großbritannien, Irland, Portugal', 'Finnland, Griechenland'];
const SPALTE = { Klein: '205px', Mittel: '300px', 'Groß': '460px' };

async function api(was, daten) {
  let r;
  try { r = await fetch('api/' + was, daten === undefined ? {} : { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(daten) }); }
  catch { throw new Error('AshtaCam antwortet nicht.'); }
  const j = await r.json().catch(() => null);
  if (!r.ok) throw Object.assign(new Error(j?.fehler ?? 'Unerwarteter Fehler ' + r.status), { anmeldung: !!j?.anmeldung });
  return j;
}
const zahl = n => n + (n === 1 ? ' Kamera' : ' Kameras');
const yi = k => k.art === 'yi';
const merken = (k, v) => { try { localStorage[k] = v; } catch { } };
const gemerkt = k => { try { return localStorage[k]; } catch { } };

/** grund: was gerade statt des Livebilds zu lesen ist, leer bei laufendem Bild. */
function lage(k, grund = '') {
  if (k.lage === 'neustart') return ['Startet neu', 'neustart'];
  if (k.lage === 'weg') return [/passwort/i.test(k.fehler) ? k.fehler : 'Nicht erreichbar', 'weg'];
  if (k.lage === 'offen') return ['Verbinde …', ''];
  return k.werte?.an === 'no' ? ['Aus', ''] : !grund ? ['Live', 'da'] : grund === 'Verbinde …' ? [grund, ''] : ['Kein Bild', 'weg'];
}

const Wahl = ({ name, aus, wert, setzen, gesperrt }) => html`<div class="wahl" role="group" aria-label=${name}>${aus.map(o => {
  const [w, t] = Array.isArray(o) ? o : [o, o];
  return html`<button type="button" key=${w} aria-pressed=${w === wert} disabled=${gesperrt} onClick=${() => setzen(w)}>${t}</button>`;
})}</div>`;

/** Livebild. Läuft nur, solange es wirklich zu sehen ist. */
function Bild({ k, video, klein, videoFehler, halter, sagt, entwurf, gezogen }) {
  const kasten = useRef(), film = useRef(), leinwand = useRef();
  const [text, setText] = useState('Verbinde …'), [sichtbar, setSichtbar] = useState(false), [masse, setMasse] = useState([16, 9]);
  useEffect(() => {
    let da = false;
    const neu = () => setSichtbar(da && !document.hidden);   // auch bei minimiertem Fenster oder anderem Tab anhalten
    const w = new IntersectionObserver(e => { da = e.at(-1).isIntersecting; neu(); }, { rootMargin: '100px' });
    w.observe(kasten.current);
    document.addEventListener('visibilitychange', neu);
    return () => { w.disconnect(); document.removeEventListener('visibilitychange', neu); };
  }, []);
  const aus = k.werte?.an === 'no', zeigen = sichtbar && !aus && (k.lage === 'da' || k.lage === 'offen' && k.art === 'netz');
  const adresse = k.art === 'usb' ? 'usb:' + k.adresse : video && video + encodeURIComponent(k.id + (klein ? '_klein' : ''));
  useEffect(() => {
    if (!zeigen || !adresse) return;
    setText('Verbinde …');
    if (halter) halter.current = { film: film.current, leinwand: leinwand.current };
    const ende = k.art === 'usb' ? webcam(k.adresse, film.current, setText) : spielen(adresse, film.current, leinwand.current, setText);
    return () => { ende(); if (halter) halter.current = null; };
  }, [zeigen, adresse]);
  const grund = k.lage === 'neustart' ? 'Startet neu …' : k.lage === 'weg' ? (k.fehler && k.fehler !== 'nicht erreichbar' && k.fehler !== 'keine Antwort' ? k.fehler : 'Nicht erreichbar') : aus ? 'Kamera ist aus'
    : k.art !== 'usb' && videoFehler ? videoFehler : text;
  useEffect(() => sagt(k.id, grund), [grund]);
  // Das Seitenverhältnis steht erst mit dem ersten Bild fest und kann sich ändern, wenn die Kamera umgestellt wird.
  const messen = () => { const q = quelle(film.current, leinwand.current); if (q.b && q.t) setMasse(m => m[0] === q.b && m[1] === q.t ? m : [q.b, q.t]); };
  useEffect(() => { if (!text) messen(); }, [text]);
  // Beim Einstellen ist das ganze Bild zu sehen, sonst nur der Zuschnitt: „ganz“ ragt dann über „rahmen“ hinaus.
  const quer = k.drehung % 2, z = entwurf || !k.zuschnitt ? GANZ : k.zuschnitt, verdeckt = (entwurf ?? k).verdeckt;
  const form = (quer ? masse[1] / masse[0] : masse[0] / masse[1]) * z.breite / z.hoehe, da = zeigen && !text;
  const stil = { rotate: k.drehung * 90 + 'deg' };
  return html`<span class=${'bild' + (form < 1 ? ' hochkant' : '')} ref=${kasten}>
    <span class="rahmen" style=${{ '--form': form, visibility: da ? '' : 'hidden' }}><span class=${'ganz' + (quer ? ' quer' : '')} style=${{ left: -z.x / z.breite * 100 + '%', top: -z.y / z.hoehe * 100 + '%', width: 100 / z.breite + '%', height: 100 / z.hoehe + '%' }}>
      <video ref=${film} muted playsinline style=${stil} onResize=${messen}></video>
      <canvas ref=${leinwand} hidden style=${stil}></canvas>
      ${verdeckt.map(v => html`<span class="schwarz" style=${lageVon(v)}></span>`)}
      ${entwurf && da && html`<${Ziehen} zuschnitt=${entwurf.zuschnitt} gezogen=${gezogen} />`}
    </span></span>
    ${grund && html`<span class="text">${grund}</span>`}
  </span>`;
}

const GANZ = { x: 0, y: 0, breite: 1, hoehe: 1 };
const lageVon = b => ({ left: b.x * 100 + '%', top: b.y * 100 + '%', width: b.breite * 100 + '%', height: b.hoehe * 100 + '%' });
/** Was gerade läuft, Video oder einzelne JPG-Bilder, und wie groß es ungedreht ist. */
const quelle = (film, leinwand) => leinwand.hidden ? { q: film, b: film.videoWidth, t: film.videoHeight } : { q: leinwand, b: leinwand.width, t: leinwand.height };

/** Liegt beim Einstellen über dem Bild: Rechteck aufziehen. */
function Ziehen({ zuschnitt, gezogen }) {
  const [von, setVon] = useState(null), [bis, setBis] = useState(null);
  const punkt = e => { const r = e.currentTarget.getBoundingClientRect(), g = x => Math.min(1, Math.max(0, x)); return [g((e.clientX - r.left) / r.width), g((e.clientY - r.top) / r.height)]; };
  const feld = (a, b) => ({ x: Math.min(a[0], b[0]), y: Math.min(a[1], b[1]), breite: Math.abs(a[0] - b[0]), hoehe: Math.abs(a[1] - b[1]) });
  return html`<span class="ziehen" onPointerDown=${e => { if (e.button) return; e.currentTarget.setPointerCapture(e.pointerId); setVon(punkt(e)); setBis(punkt(e)); }}
    onPointerMove=${e => von && setBis(punkt(e))} onPointerCancel=${() => setVon(null)}
    onPointerUp=${e => { if (!von) return; const f = feld(von, punkt(e)); setVon(null); if (f.breite >= 0.01 && f.hoehe >= 0.01) gezogen(f); }}>
    ${zuschnitt && html`<span class="bleibt" style=${lageVon(zuschnitt)}></span>`}${von && html`<span class="strich" style=${lageVon(feld(von, bis))}></span>`}</span>`;
}

function App() {
  const [stand, setStand] = useState(null), [bruch, setBruch] = useState('');
  const [seite, setSeite] = useState('uebersicht'), [gross, setGross] = useState(null);
  const [wahl, setWahl] = useState([]), [meldung, setMeldung] = useState(null), [dialog, setDialog] = useState(null);
  const [vorab, setVorab] = useState({});
  const uhr = useRef(), dran = useRef(0);
  const [gruende, setGruende] = useState({}), sagt = (id, g) => setGruende(x => x[id] === g ? x : { ...x, [id]: g });

  async function holen() {
    const meine = ++dran.current;
    try { const s = await api('zustand'); if (meine === dran.current) { setStand(s); setBruch(''); } }
    catch (x) { if (meine === dran.current) setBruch(x.message); }
  }
  useEffect(() => {
    holen();
    const wieder = () => { if (!document.hidden) holen(); };
    const t = setInterval(wieder, 2000);
    document.addEventListener('visibilitychange', wieder);
    return () => { clearInterval(t); document.removeEventListener('visibilitychange', wieder); };
  }, []);
  function sage(text, fehler) {
    clearTimeout(uhr.current);
    setMeldung({ text, fehler });
    uhr.current = setTimeout(() => setMeldung(null), fehler ? 8000 : 3500);
  }

  const kameras = (stand?.kameras ?? []).map(k => vorab[k.id] && k.werte ? { ...k, werte: { ...k.werte, ...vorab[k.id] } } : k);
  const nenne = ids => ids.length === 1 ? kameras.find(k => k.id === ids[0])?.name ?? '' : zahl(ids.length);
  const auflisten = f => { const e = Object.entries(f); return e.slice(0, 3).map(([id, t]) => `${nenne([id])}: ${t}`).join(', ') + (e.length > 3 ? ` und ${e.length - 3} weitere` : ''); };

  async function schalten(ids, was, wert, text) {
    if (!ids.length) return sage('Gerade ist keine yi-hack-Kamera erreichbar.', true);
    setVorab(v => { const n = { ...v }; ids.forEach(i => { n[i] = { ...n[i], [was]: wert }; }); return n; });
    try {
      const f = await api('schalten', { ids, was, wert });
      if (Object.keys(f).length) sage('Nicht geklappt: ' + auflisten(f), true);
      else if (text) sage(text + ': ' + nenne(ids));
    } catch (x) { sage(x.message, true); }
    await holen();
    setVorab(v => { const n = { ...v }; ids.forEach(i => { if (n[i]) { n[i] = { ...n[i] }; delete n[i][was]; } }); return n; });
  }
  async function neustart(ids) {
    setDialog(null);
    try { const f = await api('neustart', { ids }); Object.keys(f).length ? sage('Nicht geklappt: ' + auflisten(f), true) : sage('Neustart läuft: ' + nenne(ids)); }
    catch (x) { sage(x.message, true); }
    holen();
  }
  async function entfernen(k) {
    setDialog(null);
    try { await api('entfernen', { id: k.id }); setSeite('uebersicht'); sage(k.name + ' ist aus der Liste entfernt'); }
    catch (x) { sage(x.message, true); }
    holen();
  }
  const waehle = id => setWahl(w => w.includes(id) ? w.filter(x => x !== id) : [...w, id]);
  // Entfernte Kameras dürfen nicht unsichtbar ausgewählt bleiben.
  const gewaehlt = wahl.filter(id => kameras.some(k => k.id === id && yi(k)));

  const g = kameras.find(k => k.id === gross);
  const p = { kameras, stand, gruende, sagt, wahl: gewaehlt, setWahl, waehle, schalten, sage, setDialog, holen, zeige: id => { setGross(id); setSeite('gross'); }, zu: setSeite };
  if (!stand) return html`<div class="huelle"><main><div class="leer"><p>${bruch || 'AshtaCam startet …'}</p></div></main></div>`;
  return html`<div class="huelle">
    <header class="kopf">
      <div class="marke"><svg aria-hidden="true" width="40" height="40" viewBox="0 0 40 40"><rect width="40" height="40" rx="10" fill="#0e6a78" /><circle cx="20" cy="21" r="11" fill="#eaf7f8" /><circle cx="20" cy="21" r="6" fill="#12303a" /><circle cx="32" cy="8" r="3.5" fill="#ff7a1a" /></svg><span>AshtaCam<small>${stand.version}</small></span></div>
      <nav aria-label="Bereiche">${[['uebersicht', 'Übersicht'], ['einrichten', 'Gemeinsam einrichten']].map(([id, t]) => html`<button type="button" aria-current=${seite === id || id === 'uebersicht' && seite === 'gross' ? 'page' : 'false'} onClick=${() => setSeite(id)}>${t}</button>`)}</nav>
      <button type="button" onClick=${() => setDialog({ art: 'neu' })}>Kamera hinzufügen</button>
    </header>
    <main>
      ${bruch && html`<p class="streifen" role="alert">${bruch}</p>`}
      ${seite === 'einrichten' ? html`<${Einrichten} ...${p} />` : seite === 'gross' && g ? html`<${Gross} k=${g} ...${p} />` : html`<${Uebersicht} ...${p} />`}
    </main>
    <div class="meldung" role="status">${meldung && html`<p class=${meldung.fehler ? 'fehler' : ''}>${meldung.text}</p>`}</div>
    ${dialog?.art === 'neustart' && html`<${Dialog} titel=${nenne(dialog.ids) + ' neu starten?'} schmal zu=${() => setDialog(null)}>
      <p>Während des Neustarts gibt es kein Bild.</p>
      <div class="knoepfe"><button type="button" onClick=${() => setDialog(null)}>Abbrechen</button><button type="button" class="haupt" onClick=${() => neustart(dialog.ids)}>Neu starten</button></div><//>`}
    ${dialog?.art === 'entfernen' && html`<${Dialog} titel=${dialog.k.name + ' entfernen?'} schmal zu=${() => setDialog(null)}>
      <p>AshtaCam zeigt die Kamera dann nicht mehr an. Auf der Kamera selbst ändert sich nichts.</p>
      <div class="knoepfe"><button type="button" onClick=${() => setDialog(null)}>Abbrechen</button><button type="button" class="gefahr" onClick=${() => entfernen(dialog.k)}>Entfernen</button></div><//>`}
    ${dialog?.art === 'neu' && html`<${Neu} ...${p} />`}
    ${dialog?.art === 'bearbeiten' && html`<${Bearbeiten} k=${dialog.k} ...${p} />`}
  </div>`;
}

function Uebersicht({ kameras, stand, gruende, sagt, wahl, setWahl, waehle, schalten, sage, setDialog, zeige, zu }) {
  const [suche, setSuche] = useState(''), [filter, setFilter] = useState('Alle'), [eigene, setEigene] = useState(gemerkt('groesse'));
  const groesse = eigene in SPALTE ? eigene : kameras.length > 12 ? 'Klein' : 'Mittel';
  const alleYi = kameras.filter(yi), da = alleYi.filter(k => k.lage === 'da').map(k => k.id);
  const ziel = wahl.length ? wahl.filter(i => da.includes(i)) : da;
  const weg = kameras.filter(k => k.lage === 'weg').length, aus = alleYi.filter(k => k.lage === 'da' && k.werte?.an === 'no').length;
  const zustand = [weg && weg + ' nicht erreichbar', aus && aus + ' ausgeschaltet', kameras.some(k => k.lage === 'neustart') && 'Neustart läuft'].filter(Boolean).join(', ') || (kameras.some(k => k.lage === 'offen') ? 'Verbinde …' : 'Alle erreichbar');
  const sichtbar = kameras.filter(k => k.name.toLowerCase().includes(suche.trim().toLowerCase()) && (filter === 'Alle' || (filter === 'yi-hack') === yi(k)));
  if (!kameras.length) return html`<div class="leer"><h1>Noch keine Kameras</h1><p>AshtaCam findet Kameras in deinem Netzwerk von selbst.</p><button type="button" class="haupt" onClick=${() => setDialog({ art: 'neu' })}>Kameras suchen</button></div>`;
  return html`
    <div class="titel"><h1>${zahl(kameras.length)}</h1><span class="zustand">${zustand}</span>
      <input type="search" aria-label="Kamera suchen" placeholder="Kamera suchen" value=${suche} onInput=${e => setSuche(e.target.value)} />
      <${Wahl} name="Anzeigen" aus=${['Alle', 'yi-hack', 'Andere']} wert=${filter} setzen=${setFilter} />
      <${Wahl} name="Bildgröße" aus=${Object.keys(SPALTE)} wert=${groesse} setzen=${w => { setEigene(w); merken('groesse', w); }} />
    </div>
    ${alleYi.length > 0 && html`<section class=${'leiste' + (wahl.length ? ' gewaehlt' : '')} aria-label="Mehrere Kameras schalten">
      <strong>${wahl.length ? zahl(wahl.length) + ' ausgewählt' : 'Alle yi-hack-Kameras'}</strong>
      ${[['an', 'Kamera'], ['ir', 'Nachtsicht'], ['led', 'LED']].map(([w, t]) => html`<div key=${w}><span>${t}</span><button type="button" aria-label=${t + ' an'} onClick=${() => schalten(ziel, w, 'yes', t + ' an')}>An</button><button type="button" aria-label=${t + ' aus'} onClick=${() => schalten(ziel, w, 'no', t + ' aus')}>Aus</button></div>`)}
      <div class="rechts">${wahl.length > 0 && html`<button type="button" aria-label="Auswahl aufheben" onClick=${() => setWahl([])}>Aufheben</button>`}
        <button type="button" onClick=${() => ziel.length ? setDialog({ art: 'neustart', ids: ziel }) : sage('Gerade ist keine yi-hack-Kamera erreichbar.', true)}>Neu starten</button>
        <button type="button" onClick=${() => { if (!wahl.length) setWahl(alleYi.map(k => k.id)); zu('einrichten'); }}>Einrichten</button></div>
    </section>`}
    <div class="kacheln" style=${{ '--spalte': SPALTE[groesse] }}>${sichtbar.map(k => {
      const [text, farbe] = lage(k, gruende[k.id]), gew = wahl.includes(k.id), fest = k.lage !== 'da' || !k.werte;
      return html`<article key=${k.id} class=${'kachel' + (gew ? ' gewaehlt' : '')}>
        <button type="button" class="bild" aria-label=${k.name + ' groß anzeigen'} onClick=${() => zeige(k.id)}><${Bild} sagt=${sagt} k=${k} video=${stand.video} videoFehler=${stand.videoFehler} klein=${groesse !== 'Groß'} /></button>
        <div class="name">${yi(k) && html`<label><input type="checkbox" aria-label=${k.name + ' auswählen'} checked=${gew} onChange=${() => waehle(k.id)} /></label>`}<strong title=${k.name}>${k.name}</strong><span class="lage"><span class=${'punkt ' + farbe}></span>${text}</span></div>
        ${yi(k) ? html`<div class="schalter">${['an', 'ir', 'led'].map(w => { const an = k.werte?.[w] === 'yes', t = LANG[w] + (an ? ' ist an' : ' ist aus');
          return html`<button type="button" key=${w} aria-pressed=${an} aria-label=${t} title=${t} disabled=${fest} onClick=${() => schalten([k.id], w, an ? 'no' : 'yes')}>
            <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d=${PFAD[w]} /></svg>${groesse !== 'Klein' && html`<span>${{ an: 'Kamera', ir: 'Nacht', led: 'LED' }[w]}</span>`}</button>`; })}</div>`
        : html`<p class="nur klein">${k.art === 'usb' ? 'USB-Webcam' : 'Netzwerkkamera'}, nur Anzeige${k.yiGrund ? '. yi-hack: ' + k.yiGrund : ''}</p>`}
      </article>`; })}</div>
    ${!sichtbar.length && html`<p>Keine Kamera passt zu Suche und Filter.</p>`}`;
}

function dauer(s) {
  const m = Math.floor(parseFloat(s) / 60);
  if (!(m >= 0)) return 'unbekannt';
  const w = (n, e, v) => n + ' ' + (n === 1 ? e : v);
  return m < 60 ? w(m, 'Minute', 'Minuten') : m < 2880 ? w(Math.floor(m / 60), 'Stunde', 'Stunden') : w(Math.floor(m / 1440), 'Tag', 'Tagen');
}

/** Warum die Schalter gerade grau sind, leer wenn sie gehen. */
const grauWeil = k => k.lage === 'neustart' ? 'Die Kamera startet neu.'
  : k.lage === 'weg' ? `Geht gerade nicht: ${k.fehler || 'nicht erreichbar'}. AshtaCam versucht es weiter.`
  : k.werte && k.lage === 'da' ? '' : k.fehler ? `Einstellungen nicht gelesen: ${k.fehler}. AshtaCam versucht es weiter.` : 'Einstellungen werden gelesen …';

function Gross({ k, kameras, stand, gruende, sagt, schalten, sage, setDialog, holen, zeige, zu }) {
  const halter = useRef(null), [text, farbe] = lage(k, gruende[k.id]), fest = k.lage !== 'da' || !k.werte, i = kameras.findIndex(x => x.id === k.id);
  const [entwurf, setEntwurf] = useState(null), [was, setWas] = useState('Zuschneiden');   // entwurf: Bereiche, solange sie eingestellt werden
  const geh = d => zeige(kameras[(i + d + kameras.length) % kameras.length].id);
  async function einzelbild() {
    const h = halter.current, { q, b, t } = h ? quelle(h.film, h.leinwand) : {};
    if (!q || !b || !t || (q === h.film && q.readyState < 2)) return sage('Gerade kein Bild von ' + k.name, true);
    const c = document.createElement('canvas'), [gb, gt] = k.drehung % 2 ? [t, b] : [b, t];
    // Nach außen gerundet, damit von Ausgeblendetem kein Rand stehen bleibt.
    const punkte = v => { const x = Math.floor(v.x * gb + 1e-6), y = Math.floor(v.y * gt + 1e-6); return [x, y, Math.ceil((v.x + v.breite) * gb - 1e-6) - x, Math.ceil((v.y + v.hoehe) * gt - 1e-6) - y]; };
    const [x, y, breite, hoehe] = punkte(k.zuschnitt ?? GANZ);
    [c.width, c.height] = [breite, hoehe];
    const stift = c.getContext('2d');
    stift.translate(gb / 2 - x, gt / 2 - y);
    stift.rotate(k.drehung * Math.PI / 2);
    stift.drawImage(q, -b / 2, -t / 2, b, t);
    stift.setTransform(1, 0, 0, 1, -x, -y);
    for (const v of k.verdeckt) stift.fillRect(...punkte(v));
    try {
      const daten = await new Promise(f => c.toBlob(f, 'image/jpeg', 0.95));
      const r = await fetch('api/einzelbild?name=' + encodeURIComponent(k.name), { method: 'POST', body: daten }), j = await r.json();
      r.ok ? sage('Gespeichert: ' + j) : sage(j.fehler, true);
    } catch { sage('Das Bild ließ sich nicht speichern.', true); }
  }
  async function drehen() { try { await api('drehen', { id: k.id }); await holen(); } catch (x) { sage(x.message, true); } }
  async function fertig() {
    try { await api('zuschneiden', { id: k.id, ...entwurf }); await holen(); setEntwurf(null); sage('Gespeichert'); } catch (x) { sage(x.message, true); }
  }
  const gezogen = f => setEntwurf(e => was === 'Zuschneiden' ? { ...e, zuschnitt: f } : { ...e, verdeckt: [...e.verdeckt, f] });
  const s = k.status, fakten = [['Adresse', k.adresse]];
  if (yi(k)) fakten.push(['yi-hack', s?.version || 'unbekannt'], ['WLAN-Signal', s?.wlan ? s.wlan + ' %' : 'unbekannt'], ['SD-Karte frei', !s ? 'unbekannt' : s.sd === 'N/A' || !s.sd ? 'keine Karte' : s.sd.replace('%', ' %')], ['Läuft seit', s ? dauer(s.laeuft) : 'unbekannt']);
  return html`
    <div class="zeile"><button type="button" onClick=${() => zu('uebersicht')}>Zur Übersicht</button><h1 style=${{ margin: '0 8px' }}>${k.name}</h1><span class="lage dehnen"><span class=${'punkt ' + farbe}></span>${text}</span>
      ${!entwurf && html`<button type="button" title="Nur einen Teil des Bildes zeigen oder Stellen schwärzen" onClick=${() => setEntwurf({ zuschnitt: k.zuschnitt, verdeckt: k.verdeckt })}>Zuschneiden</button><button type="button" title="Anzeige um 90° im Uhrzeigersinn drehen" onClick=${drehen}>Drehen</button>${kameras.length > 1 && html`<button type="button" onClick=${() => geh(-1)}>Vorige</button><button type="button" onClick=${() => geh(1)}>Nächste</button>`}`}</div>
    <div class="gross"><div class="links"><${Bild} sagt=${sagt} key=${k.id} k=${k} video=${stand.video} videoFehler=${stand.videoFehler} halter=${halter} entwurf=${entwurf} gezogen=${gezogen} />
      ${entwurf ? html`<p>${was === 'Zuschneiden' ? 'Zieh mit der Maus ein Rechteck auf. Nur dieser Teil bleibt zu sehen.' : 'Zieh mit der Maus ein Rechteck auf. Diese Stelle wird schwarz.'} Die Aufnahmen der Kamera ändern sich nicht.</p>
      <div class="zeile"><${Wahl} name="Was das Rechteck macht" aus=${['Zuschneiden', 'Ausblenden']} wert=${was} setzen=${setWas} />
        ${was === 'Zuschneiden' ? html`<button type="button" disabled=${!entwurf.zuschnitt} onClick=${() => setEntwurf({ ...entwurf, zuschnitt: null })}>Ganzes Bild</button>` : html`<button type="button" disabled=${!entwurf.verdeckt.length} onClick=${() => setEntwurf({ ...entwurf, verdeckt: entwurf.verdeckt.slice(0, -1) })}>Letzte weg</button>`}
        <span class="dehnen"></span><button type="button" onClick=${() => setEntwurf(null)}>Abbrechen</button><button type="button" class="haupt" onClick=${fertig}>Speichern</button></div>`
      : html`<div class="zeile"><button type="button" onClick=${einzelbild}>Einzelbild speichern</button>${yi(k) && html`<button type="button" disabled=${k.lage !== 'da'} onClick=${() => setDialog({ art: 'neustart', ids: [k.id] })}>Neu starten</button>`}<button type="button" onClick=${() => setDialog({ art: 'bearbeiten', k })}>Bearbeiten</button><button type="button" class="gefahr" style=${{ marginLeft: 'auto' }} onClick=${() => setDialog({ art: 'entfernen', k })}>Entfernen</button></div>`}</div>
      <aside class="karte">${yi(k) ? html`<h2>Steuern</h2>${fest && html`<p class=${k.fehler ? 'warnung' : ''} role="status">${grauWeil(k)}</p>`}<div class=${fest ? 'aus' : ''}>
        ${REGLER.map(([w, t]) => { const an = k.werte?.[w] === 'yes'; return html`<div class="regler" key=${w}><span>${t}</span><button type="button" class="kippen" role="switch" aria-checked=${an} aria-label=${t} disabled=${fest} onClick=${() => schalten([k.id], w, an ? 'no' : 'yes')}><span></span></button></div>`; })}
        <div class="stufe"><span>Bewegung erkennen</span><${Wahl} name="Empfindlichkeit der Bewegungserkennung" aus=${STUFEN} wert=${k.werte?.stufe} gesperrt=${fest} setzen=${w => schalten([k.id], 'stufe', w)} /></div></div>`
      : html`<p style=${{ marginBottom: '12px' }}>${k.yiGrund ? `Auf dieser Kamera läuft vermutlich yi-hack, steuern lässt sie sich aber noch nicht: ${k.yiGrund}. AshtaCam versucht es jede Minute neu. Benutzername und Passwort änderst du unter „Bearbeiten“.` : 'Diese Kamera zeigt AshtaCam nur an.'}</p>`}
        <div class="fakten"><h2>Zustand</h2><dl>${fakten.map(([a, b]) => html`<dt>${a}</dt><dd>${b}</dd>`)}</dl></div></aside></div>`;
}

const PUNKTE = [
  { id: 'zone', text: 'Uhrzeit und Zeitzone', hinweis: 'Uhrzeit aus dem Internet, Sommerzeit automatisch' },
  { id: 'cloud', text: 'Hersteller-Cloud', hinweis: 'Abgeschaltet geht auch die YI-App mit dieser Kamera nicht mehr', opt: [[false, 'Abschalten'], [true, 'Erlauben']] },
  { id: 'sdOhneCloud', text: 'Ohne Cloud auf SD-Karte aufnehmen', hinweis: 'Wirkt nur bei abgeschalteter Cloud', opt: [[true, 'An'], [false, 'Aus']] },
  { id: 'login', text: 'Anmeldung für Bild und Steuerung', hinweis: 'Ohne Passwort kann jeder im Heimnetz zusehen. AshtaCam merkt es sich.' },
  { id: 'telnetFtp', text: 'Telnet und FTP', hinweis: 'Alte, unverschlüsselte Zugänge zur Kamera', opt: [[false, 'Abschalten'], [true, 'Erlauben']] },
];

function Einrichten({ kameras, stand, wahl, setWahl, waehle, sage, holen }) {
  const [dabei, setDabei] = useState({}), [wert, setWert] = useState({ zone: ZONEN[0], cloud: false, sdOhneCloud: true, telnetFtp: false, benutzer: '', passwort: '' });
  const [neu, setNeu] = useState(true), [gesendet, setGesendet] = useState(false), lief = useRef(false);
  const alle = kameras.filter(yi), lauf = stand.lauf, erg = gesendet || lauf.aktiv ? lauf.ergebnisse : {};
  useEffect(() => {
    if (lief.current && !lauf.aktiv) {
      const e = Object.values(lauf.ergebnisse), gut = e.filter(x => x === 'übertragen').length;
      sage(gut === e.length ? zahl(gut) + ' eingerichtet' : `${gut} von ${e.length} Kameras eingerichtet. Der Grund steht links.`, gut !== e.length);
    }
    lief.current = lauf.aktiv;
  }, [lauf.aktiv]);
  const setze = (id, w, feld = id) => { setWert(x => ({ ...x, [feld]: w })); setDabei(x => ({ ...x, [id]: true })); setGesendet(false); };
  const anzahl = PUNKTE.filter(p => dabei[p.id]).length, erlaubt = /^[A-Za-z0-9._-]{1,60}$/;
  const fehlt = lauf.aktiv ? '' : !wahl.length ? 'Noch keine Kamera gewählt' : !anzahl ? 'Noch nichts angehakt'
    : dabei.login && (!wert.benutzer || !wert.passwort) ? 'Benutzername oder Passwort fehlt' : dabei.login && !(erlaubt.test(wert.benutzer) && erlaubt.test(wert.passwort)) ? 'Anmeldung: nur Buchstaben ohne Umlaute, Ziffern und . - _' : '';
  async function senden() {
    const w = {};
    for (const id of ['zone', 'cloud', 'sdOhneCloud', 'telnetFtp']) if (dabei[id]) w[id] = wert[id];
    if (dabei.login) { w.benutzer = wert.benutzer; w.passwort = wert.passwort; }
    try { await api('einrichten', { ids: wahl, werte: w, neustart: neu }); lief.current = true; setGesendet(true); } catch (x) { sage(x.message, true); }
    holen();
  }
  if (!alle.length) return html`<div class="leer"><h1>Gemeinsam einrichten</h1><p>Das geht mit Kameras, auf denen yi-hack läuft. Davon ist noch keine in der Liste.</p></div>`;
  return html`<h1>Gemeinsam einrichten</h1><div class="einrichten">
    <section class="karte"><div class="zeile"><h2 class="dehnen">1. Kameras</h2><button type="button" disabled=${lauf.aktiv} onClick=${() => { setWahl(wahl.length === alle.length ? [] : alle.map(k => k.id)); setGesendet(false); }}>${wahl.length === alle.length ? 'Keine' : 'Alle'}</button></div>
      <div class="liste">${alle.map(k => { const e = erg[k.id]; return html`<label class="haken" key=${k.id}><input type="checkbox" disabled=${lauf.aktiv} checked=${wahl.includes(k.id)} onChange=${() => waehle(k.id)} /><strong>${k.name}</strong><span class=${'ergebnis ' + (e === 'übertragen' ? 'gut' : e && e !== 'wartet' && e !== 'sendet' || !e && k.lage === 'weg' ? 'schlecht' : '')}>${e ?? (k.lage === 'da' ? k.adresse : lage(k)[0])}</span></label>`; })}</div>
      <p class="klein">Kameras ohne yi-hack fehlen hier, weil AshtaCam sie nur anzeigt.</p></section>
    <section class="karte"><h2>2. Was soll überall gleich sein?</h2><p class="klein" style=${{ margin: '2px 0 8px' }}>Nur was angehakt ist, wird geändert. Alles andere bleibt auf jeder Kamera, wie es ist.</p>
      ${PUNKTE.map(p => html`<div class="punktzeile" key=${p.id}><label class="haken"><input type="checkbox" checked=${!!dabei[p.id]} onChange=${() => { setDabei(x => ({ ...x, [p.id]: !x[p.id] })); setGesendet(false); }} /><span><strong>${p.text}</strong><br /><span class="klein">${p.hinweis}</span></span></label><div>
        ${p.id === 'zone' && html`<select aria-label="Zeitzone" value=${wert.zone} onChange=${e => setze('zone', e.target.value)}>${ZONEN.map(z => html`<option value=${z}>${z}</option>`)}</select>`}
        ${p.opt && html`<${Wahl} name=${p.text} aus=${p.opt} wert=${wert[p.id]} setzen=${w => setze(p.id, w)} />`}
        ${p.id === 'login' && html`<input type="text" autocomplete="off" aria-label="Benutzername" placeholder="Benutzername" value=${wert.benutzer} onInput=${e => setze('login', e.target.value, 'benutzer')} /><input type="password" autocomplete="new-password" aria-label="Passwort" placeholder="Passwort" value=${wert.passwort} onInput=${e => setze('login', e.target.value, 'passwort')} />`}</div></div>`)}
      <div class="punktzeile"><label class="haken"><input type="checkbox" checked=${neu} onChange=${() => setNeu(!neu)} /><span>Kameras danach neu starten<br /><span class="klein">Die Änderungen gelten erst nach einem Neustart.</span></span></label>
        <div class="absenden"><span class="warnung">${fehlt}</span><button type="button" class="haupt" disabled=${!!fehlt || lauf.aktiv} onClick=${senden}>${lauf.aktiv ? 'Wird gesendet …' : wahl.length ? 'An ' + zahl(wahl.length) + ' senden' : 'Senden'}</button></div></div>
    </section></div>`;
}

function Dialog({ titel, schmal, zu, children }) {
  const d = useRef();
  useEffect(() => {
    const vorher = document.activeElement;
    d.current.querySelector('input,button')?.focus();
    return () => vorher?.focus?.();
  }, []);
  function taste(e) {
    if (e.key === 'Escape') zu();
    if (e.key !== 'Tab') return;
    const l = [...d.current.querySelectorAll('button:not(:disabled),input,select')], erste = l[0], letzte = l.at(-1);
    if (e.shiftKey ? document.activeElement === erste : document.activeElement === letzte) { e.preventDefault(); (e.shiftKey ? letzte : erste)?.focus(); }
  }
  return html`<div class="schleier" onKeyDown=${taste}><div ref=${d} class=${'dialog' + (schmal ? ' schmal' : '')} role="dialog" aria-modal="true" aria-label=${titel}><h2>${titel}</h2>${children}</div></div>`;
}

const Feld = ({ text, wert, setzen, ...rest }) => html`<label>${text}<input type="text" autocomplete="off" value=${wert} onInput=${e => setzen(e.target.value)} ...${rest} /></label>`;

function Neu({ kameras, sage, setDialog, holen }) {
  const [weg, setWeg] = useState('netz'), [funde, setFunde] = useState(null), [fehler, setFehler] = useState(''), [usb, setUsb] = useState(null), [laeuft, setLaeuft] = useState(false);
  const [f, setF] = useState({ art: 'yi', name: '', adresse: '', benutzer: '', passwort: '' });
  async function suchen() { setFunde(null); setFehler(''); try { setFunde(await api('suchen', {})); } catch (x) { setFunde([]); setFehler(x.message); } }
  useEffect(() => { suchen(); }, []);
  useEffect(() => { setFehler(''); if (weg === 'usb') webcams().then(l => setUsb(l.map(d => d.label))).catch(() => { setUsb([]); setFehler('Windows erlaubt den Zugriff auf die Webcam nicht.'); }); }, [weg]);
  const vorschlag = () => { for (let i = 1; ; i++) if (!kameras.some(k => k.name.toLowerCase() === 'cam' + i)) return 'Cam' + i; };
  async function dazu(k) {
    setLaeuft(true); setFehler('');
    try { await api('speichern', k); await holen(); sage(k.name + ' ist in der Übersicht'); return true; }
    catch (x) { if (k.still) throw x; setFehler(x.message); return false; }
    finally { setLaeuft(false); }
  }
  const drin = (art, a) => kameras.some(k => k.art === art && k.adresse === a);
  const rechner = a => { try { return new URL(a.includes('://') ? a.replace(/^rtsps?:/, 'http:') : 'http://' + a).hostname; } catch { return a; } };
  const schonDa = x => x.drin || kameras.some(k => k.art !== 'usb' && rechner(k.adresse) === rechner(x.rechner));
  return html`<${Dialog} titel="Kamera hinzufügen" zu=${() => setDialog(null)}>
    <${Wahl} name="Art der Kamera" aus=${[['netz', 'Im Netzwerk'], ['adresse', 'Adresse eingeben'], ['usb', 'USB-Webcam']]} wert=${weg} setzen=${setWeg} />
    ${weg === 'netz' && html`<div><div class="zeile" style=${{ marginBottom: '6px' }}><p class="dehnen" role="status">${funde === null ? 'Suche läuft, das dauert ein paar Sekunden …' : funde.length ? 'Im Netzwerk gefunden:' : 'Keine Kamera gefunden.'}</p>${funde !== null && html`<button type="button" onClick=${suchen}>Neu suchen</button>`}</div>
      ${funde?.map(x => html`<${Fund} key=${x.adresse} x=${x} drin=${schonDa(x)} laeuft=${laeuft} vorschlag=${vorschlag} dazu=${dazu} />`)}</div>`}
    ${weg === 'adresse' && html`<${Wahl} name="Was ist es?" aus=${[['yi', 'YI mit yi-hack'], ['netz', 'Andere Kamera']]} wert=${f.art} setzen=${w => setF({ ...f, art: w })} />
      <${Feld} text="Name" wert=${f.name} setzen=${w => setF({ ...f, name: w })} /><${Feld} text=${f.art === 'yi' ? 'Adresse der Kamera' : 'Adresse des Livebilds'} placeholder=${f.art === 'yi' ? '192.168.178.60' : 'rtsp://192.168.178.60/…'} wert=${f.adresse} setzen=${w => setF({ ...f, adresse: w })} />
      <div class="felder"><${Feld} text="Benutzername, falls nötig" wert=${f.benutzer} setzen=${w => setF({ ...f, benutzer: w })} /><${Feld} text="Passwort, falls nötig" type="password" autocomplete="new-password" wert=${f.passwort} setzen=${w => setF({ ...f, passwort: w })} /></div>
      <div><button type="button" class="haupt" disabled=${laeuft || !f.name.trim() || !f.adresse.trim()} onClick=${async () => { if (await dazu(f)) setF({ ...f, name: '', adresse: '' }); }}>${laeuft ? 'Prüfe …' : 'Hinzufügen'}</button></div>`}
    ${weg === 'usb' && html`<div>${usb === null ? html`<p>Suche Webcams …</p>` : !usb.length ? html`<p>Keine Webcam an diesem PC gefunden.</p>` : usb.map(n => html`<div class="fund" key=${n}><div class="oben"><strong class="dehnen">${n}</strong><button type="button" disabled=${laeuft || drin('usb', n)} onClick=${() => dazu({ art: 'usb', name: n.replace(/\s*\([0-9a-f]{4}:[0-9a-f]{4}\)$/i, '').slice(0, 60), adresse: n })}>${drin('usb', n) ? 'Hinzugefügt' : 'Hinzufügen'}</button></div></div>`)}</div>`}
    ${fehler && html`<p class="warnung" role="alert">${fehler}</p>`}
    <div class="knoepfe"><button type="button" onClick=${() => setDialog(null)}>Schließen</button></div><//>`;
}

function Fund({ x, drin, laeuft, vorschlag, dazu }) {
  const [auf, setAuf] = useState(false), [name, setName] = useState(''), [b, setB] = useState(''), [p, setP] = useState(''), [fehler, setFehler] = useState('');
  async function los() {
    setFehler('');
    try { await dazu({ art: x.art, name, adresse: x.adresse, benutzer: b, passwort: p, still: true }); setAuf(false); } catch (e) { setFehler(e.message); }
  }
  const art = x.art === 'yi' ? (x.passwort ? 'vermutlich YI mit yi-hack, Passwort nötig' : 'YI mit yi-hack, volle Steuerung') : 'ONVIF, nur Anzeige';
  return html`<div class="fund"><div class="oben"><span class="dehnen"><strong>${x.name || 'Kamera'}</strong><br /><span class="klein">${x.rechner}, ${art}</span></span><button type="button" disabled=${drin || laeuft} onClick=${() => { setAuf(!auf); setName(x.name && !/^(netzwerkkamera|yi-?hack.*)$/i.test(x.name) ? x.name : vorschlag()); }}>${drin ? 'Hinzugefügt' : auf ? 'Abbrechen' : 'Hinzufügen'}</button></div>
    ${auf && !drin && html`<div class="felder"><${Feld} text="Name" wert=${name} setzen=${setName} />${x.passwort && html`<${Feld} text="Benutzername" wert=${b} setzen=${setB} /><${Feld} text="Passwort" type="password" autocomplete="new-password" wert=${p} setzen=${setP} />`}</div>
      ${fehler && html`<p class="warnung" role="alert">${fehler}</p>`}<div><button type="button" class="haupt" disabled=${laeuft || !name.trim()} onClick=${los}>${laeuft ? 'Prüfe …' : 'In die Übersicht'}</button></div>`}</div>`;
}

function Bearbeiten({ k, sage, setDialog, holen }) {
  const [f, setF] = useState({ name: k.name, adresse: k.adresse, benutzer: k.benutzer, passwort: '' }), [fehler, setFehler] = useState(''), [laeuft, setLaeuft] = useState(false);
  async function speichern() {
    setLaeuft(true); setFehler('');
    try { await api('speichern', { ...f, id: k.id, art: k.art, passwort: f.passwort || null }); await holen(); setDialog(null); sage('Gespeichert'); } catch (x) { setFehler(x.message); }
    setLaeuft(false);
  }
  return html`<${Dialog} titel=${k.name + ' bearbeiten'} zu=${() => setDialog(null)}>
    <${Feld} text="Name" wert=${f.name} setzen=${w => setF({ ...f, name: w })} />
    ${k.art !== 'usb' && html`<${Feld} text=${yi(k) ? 'Adresse der Kamera' : 'Adresse des Livebilds'} wert=${f.adresse} setzen=${w => setF({ ...f, adresse: w })} />
      <div class="felder"><${Feld} text="Benutzername" wert=${f.benutzer} setzen=${w => setF({ ...f, benutzer: w })} /><${Feld} text="Passwort" type="password" autocomplete="new-password" placeholder=${k.benutzer ? 'unverändert' : ''} wert=${f.passwort} setzen=${w => setF({ ...f, passwort: w })} /></div>
      ${yi(k) && html`<p class="klein">Das ist der Zugang, den AshtaCam benutzt. Das Passwort auf der Kamera selbst änderst du unter „Gemeinsam einrichten“.</p>`}`}
    ${fehler && html`<p class="warnung" role="alert">${fehler}</p>`}
    <div class="knoepfe"><button type="button" onClick=${() => setDialog(null)}>Abbrechen</button><button type="button" class="haupt" disabled=${laeuft || !f.name.trim()} onClick=${speichern}>${laeuft ? 'Prüfe …' : 'Speichern'}</button></div><//>`;
}

render(html`<${App} />`, document.body);
