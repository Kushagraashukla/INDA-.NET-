'use strict';
const $ = id => document.getElementById(id);
let stream = null, timer = null, lastSent = '', lastAt = 0;

// ---- tabs
document.querySelectorAll('nav button').forEach(b => b.onclick = () => {
  document.querySelectorAll('nav button').forEach(x => x.classList.toggle('on', x === b));
  for (const s of ['scan', 'make', 'link']) $(s).hidden = s !== b.dataset.tab;
  if (b.dataset.tab !== 'scan') stopCam();
});

// ---- connection to the INDA computer over Bluetooth LE (no network): the PC advertises one write-only service
const SERVICE = '8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0001', CHAR = '8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0002';
let device = null, channel = null;
function say(el, text, kind) { el.textContent = text; el.className = 'msg ' + (kind || ''); }

// ---- the same scans can also travel over a USB cable. The INDA computer serves this very page on http://localhost:5081 (the phone reaches it
// through the cable, so no network is used); on that page the cable is the connection. Everywhere else Bluetooth is used.
const CABLE = ['localhost', '127.0.0.1'].includes(location.hostname) && location.port === '5081';
const CABLE_HEAD = { 'X-INDA-Scan': '1' };
let cableOn = false, cableRun = 0;
function linked() { return CABLE ? cableOn : !!channel; }
function setState() {
  const on = linked();
  $('connectBtn').hidden = on || CABLE; $('state').textContent = on ? (CABLE ? 'Connected by cable' : 'Connected') : 'Not connected'; $('state').classList.toggle('ok', on);
}
function cableSet(on, text, kind) { cableOn = on; setState(); say($('linkMsg'), text, kind); if (!on || !stream) say($('scanMsg'), text, kind); }
async function cableTalk(path, init, ms) {
  const c = new AbortController(), t = setTimeout(() => c.abort(), ms || 6000);
  try { return await fetch(path, { ...init, headers: CABLE_HEAD, cache: 'no-store', signal: c.signal }); } finally { clearTimeout(t); }
}
// Keeps the cable link alive: asks the computer whether somebody is signed in, then waits (long poll) for a scan session to start, which opens the camera.
async function cableConnect() {
  const me = ++cableRun;
  let seq = 0, announced = false;
  while (me === cableRun) {
    try {
      const r = await cableTalk('/ping');
      const [status, n] = (await r.text()).split('\n');
      if (!r.ok) throw new Error('bad');
      if (status !== 'ready') { cableSet(false, 'Cable connected. Sign in to INDA on the computer first.', 'bad'); seq = +n; announced = false; await new Promise(x => setTimeout(x, 3000)); continue; }
      if (!announced) { cableSet(true, 'Connected by cable. Scan a barcode.', 'ok'); seq = +n; announced = true; }
      const s = await cableTalk('/session?after=' + seq, {}, 30000);
      if (s.status === 200) { const [m, code] = (await s.text()).split('\n'); seq = +m; if (code) { cableSet(true, 'Ready. Scan the weapon barcode.', 'ok'); startCam(); } }
      else if (!s.ok && s.status !== 204) throw new Error('bad');
    } catch {
      if (me !== cableRun) return;
      cableSet(false, 'Cable not connected. Plug the phone into the computer, then reload this page.', 'bad'); announced = false;
      await new Promise(x => setTimeout(x, 3000));
    }
  }
}

async function open() {
  if (!device.gatt.connected) {
    const server = await device.gatt.connect();
    channel = await (await server.getPrimaryService(SERVICE)).getCharacteristic(CHAR);
  }
  setState();
}
async function pair() {
  if (CABLE) return cableConnect();
  if (!navigator.bluetooth) return say($('linkMsg'), 'This browser has no Bluetooth. Use Chrome on Android.', 'bad');
  say($('linkMsg'), 'Looking for the INDA computer…');
  try {
    device = await navigator.bluetooth.requestDevice({ filters: [{ services: [SERVICE] }] });
    device.addEventListener('gattserverdisconnected', () => { channel = null; setState(); say($('linkMsg'), 'Disconnected. Connect again.', 'bad'); });
    await open(); say($('linkMsg'), 'Connected to ' + (device.name || 'the INDA computer') + '.', 'ok');
  } catch (e) { channel = null; setState(); const m = e.name === 'NotFoundError' ? 'No computer found. Is INDA open and signed in on the computer, with Bluetooth on?' : 'Could not connect: ' + e.message; say($('linkMsg'), m, 'bad'); say($('scanMsg'), m, 'bad'); }
}
$('pair').onclick = pair;
$('connectBtn').onclick = async () => { await pair(); if (!CABLE && channel) say($('scanMsg'), 'Connected. Scan a barcode.', 'ok'); };
$('unpair').onclick = () => { if (CABLE) { cableRun++; cableSet(false, 'Disconnected.'); return; } device?.gatt.disconnect(); channel = null; setState(); say($('linkMsg'), 'Disconnected.'); };

// ---- scan: the camera reads Code 128 and the Asset ID is handed to INDA, whose desktop app opens that weapon
async function send(code) {
  code = code.trim(); if (!code) return;
  if (code === lastSent && Date.now() - lastAt < 4000) return; // the same barcode held in view
  lastSent = code; lastAt = Date.now();
  try {
    if (CABLE) {
      if (!cableOn) throw new Error('Connect to the INDA computer first (plug in the cable and reload).');
      const r = await cableTalk('/scan', { method: 'POST', body: code });
      if (r.status === 503) throw new Error('Connect to the INDA computer first (sign in on the computer).');
      if (!r.ok) throw new Error('the computer did not accept this code.');
    } else {
      if (device && !channel) await open(); // quietly reconnect after a drop
      if (!channel) throw new Error('Connect to the INDA computer first (press Connect).');
      await channel.writeValueWithResponse(new TextEncoder().encode(code));
    }
    say($('scanMsg'), 'Sent ' + code + '. It opens on the INDA screen.', 'ok'); navigator.vibrate?.(60);
  } catch (e) { say($('scanMsg'), e.message.includes('Connect') ? e.message : 'Not sent: ' + e.message, 'bad'); }
}
$('manual').onsubmit = e => { e.preventDefault(); send($('manualId').value); $('manualId').value = ''; };

function stopCam() { clearInterval(timer); stream?.getTracks().forEach(t => t.stop()); stream = null; $('camBtn').textContent = 'Start camera'; }
$('camBtn').onclick = () => stream ? stopCam() : startCam();
async function startCam() {
  if (stream) return;
  if (!('BarcodeDetector' in window)) return say($('scanMsg'), 'This browser cannot scan. Use Chrome on Android, or type the Asset ID.', 'bad');
  try {
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
    $('cam').srcObject = stream; await $('cam').play(); $('camBtn').textContent = 'Stop camera';
    const det = new BarcodeDetector({ formats: ['code_128'] });
    timer = setInterval(async () => { try { const f = await det.detect($('cam')); if (f[0]) send(f[0].rawValue); } catch { } }, 250);
  } catch { say($('scanMsg'), 'Camera not available. Allow camera access.', 'bad'); }
}

// ---- generate: Code 128 labels that INDA's scanner page reads (same encoding as INDA's own printed barcodes)
function make() {
  const ids = [...new Set($('ids').value.split('\n').map(s => s.trim()).filter(Boolean))];
  $('labels').replaceChildren(...ids.map(id => {
    const d = document.createElement('div'); d.className = 'lbl';
    const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    try { JsBarcode(s, id, { format: 'CODE128', width: 2, height: 70, margin: 6, fontSize: 14, displayValue: true }); } catch { d.textContent = 'Cannot encode ' + id; return d; }
    d.append(s); return d;
  }));
}
$('makeBtn').onclick = make;
$('printBtn').onclick = () => { make(); window.print(); };

setState();
if (CABLE) { $('btBox').hidden = true; $('usbBox').hidden = true; $('cableBox').hidden = false; cableConnect(); }
else $('usbLink').href = 'http://localhost:5081/';
if (!CABLE && 'serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(() => { });
