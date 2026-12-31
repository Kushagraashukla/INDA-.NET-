'use strict';
const $ = id => document.getElementById(id);
let stream = null, timer = null, lastSent = '', lastAt = 0;

// ---- a desktop-started session is joined by scanning the pairing barcode shown on the computer (INDA:<token>:I|R)
let sessionToken = null, sessionOp = null, sessionDone = false;
function joinSession(code) {
  const m = /^INDA:([A-Za-z0-9_-]{16,64}):(I|R)$/.exec(code);
  if (!m) return false;
  sessionToken = m[1]; sessionOp = m[2] === 'I' ? 'ISSUE' : 'RETURN'; sessionDone = false;
  const b = $('session'); b.hidden = false; b.className = 'banner';
  b.textContent = (sessionOp === 'ISSUE' ? 'Issue weapon' : 'Return weapon') + ': now scan the weapon barcode. You confirm on the computer.';
  navigator.vibrate?.(60);
  return true;
}

// ---- tabs
document.querySelectorAll('nav button').forEach(b => b.onclick = () => {
  document.querySelectorAll('nav button').forEach(x => x.classList.toggle('on', x === b));
  for (const s of ['scan', 'make', 'link']) $(s).hidden = s !== b.dataset.tab;
  if (b.dataset.tab !== 'scan') stopCam();
});

// ---- connection to the INDA computer over Bluetooth LE (no network): the PC advertises one write-only service
const SERVICE = '8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0001', CHAR = '8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0002', SESSION_CHAR = '8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0003';
let device = null, channel = null, liveLink = null;
function say(el, text, kind) { el.textContent = text; el.className = 'msg ' + (kind || ''); }
function setState() { const on = !!channel; $('connectBtn').hidden = on; $('state').textContent = on ? 'Connected' : 'Not connected'; $('state').classList.toggle('ok', on); }

async function open() {
  if (!device.gatt.connected) {
    const server = await device.gatt.connect();
    const service = await server.getPrimaryService(SERVICE);
    channel = await service.getCharacteristic(CHAR);
    // the computer announces a new Scan & Issue / Scan & Return session here; the camera then opens by itself
    try {
      const incoming = await service.getCharacteristic(SESSION_CHAR);
      incoming.addEventListener('characteristicvaluechanged', e => {
        const text = new TextDecoder().decode(e.target.value).trim();
        if (!joinSession(text)) return;
        document.querySelector('nav button[data-tab="scan"]').click();
        say($('scanMsg'), 'Computer is waiting for a scan. Point the camera at the weapon barcode.', 'ok');
        if (!stream) $('camBtn').click();
      });
      await incoming.startNotifications();
    } catch { liveLink = false; }
    if (liveLink === null) liveLink = true;
  }
  setState();
}
async function pair() {
  if (!navigator.bluetooth) return say($('linkMsg'), 'This browser has no Bluetooth. Use Chrome on Android.', 'bad');
  say($('linkMsg'), 'Looking for the INDA computer…');
  try {
    device = await navigator.bluetooth.requestDevice({ filters: [{ services: [SERVICE] }] });
    device.addEventListener('gattserverdisconnected', () => { channel = null; setState(); say($('linkMsg'), 'Disconnected. Connect again.', 'bad'); });
    await open(); say($('linkMsg'), 'Connected to ' + (device.name || 'the INDA computer') + '.', 'ok');
  } catch (e) { channel = null; setState(); const m = e.name === 'NotFoundError' ? 'No computer found. Is INDA open and signed in on the computer, with Bluetooth on?' : 'Could not connect: ' + e.message; say($('linkMsg'), m, 'bad'); say($('scanMsg'), m, 'bad'); }
}
$('pair').onclick = pair;
$('connectBtn').onclick = async () => {
  await pair();
  if (!channel) return;
  // the camera always opens after Connect; the computer takes the next scan for the Scan & Issue / Return that is waiting
  say($('scanMsg'), liveLink ? 'Connected. Scan the weapon barcode.' : 'Connected. Scan the weapon barcode. (Live link missing: forget this computer in the phone\'s Bluetooth settings and connect again.)', liveLink ? 'ok' : 'bad');
  if (!stream) $('camBtn').click();
};
$('unpair').onclick = () => { device?.gatt.disconnect(); channel = null; setState(); say($('linkMsg'), 'Disconnected.'); };

// ---- scan: the camera reads Code 128 and the Asset ID is handed to INDA, whose desktop app opens that weapon
async function send(code) {
  code = code.trim(); if (!code) return;
  if (joinSession(code)) { lastSent = code; lastAt = Date.now(); return say($('scanMsg'), 'Joined the computer\'s session. Scan the weapon barcode.', 'ok'); }
  if (code === lastSent && Date.now() - lastAt < 4000) return; // the same barcode held in view
  lastSent = code; lastAt = Date.now();
  try {
    if (device && !channel) await open(); // quietly reconnect after a drop
    if (!channel) throw new Error('Connect to the INDA computer first (press Connect).');
    if (sessionDone) return say($('scanMsg'), 'Already sent. Confirm on the computer.', 'ok');
    await channel.writeValueWithResponse(new TextEncoder().encode(sessionToken ? sessionToken + '|' + code : code));
    navigator.vibrate?.(60);
    if (sessionToken) {
      sessionDone = true; stopCam();
      $('session').className = 'banner done'; $('session').textContent = 'Sent ' + code + '. Confirm on the computer. You can close this page.';
      say($('scanMsg'), 'Scan sent. Nothing is issued or returned from the phone.', 'ok');
    } else say($('scanMsg'), 'Sent ' + code + '. It opens on the INDA screen.', 'ok');
  } catch (e) {
    lastSent = ''; // a refused or failed scan may be tried again
    say($('scanMsg'), e.message.includes('Connect') ? e.message : sessionToken ? 'The computer did not accept this scan. The code may have expired: start again on the computer.' : 'Not sent: ' + e.message, 'bad');
  }
}
$('manual').onsubmit = e => { e.preventDefault(); send($('manualId').value); $('manualId').value = ''; };

// ---- fingerprint: the phone's own sensor is read by the browser (WebAuthn). Nothing about the finger leaves the phone;
// only the fixed text INDA-FP:OK is sent to the computer, which then shows "Fingerprint detected successfully".
// It proves that a fingerprint enrolled on THIS phone matched. It does not say which soldier it was.
const FP_KEY = 'inda.fp.credential', FP_OK = 'INDA-FP:OK';
const b64enc = buf => btoa(String.fromCharCode(...new Uint8Array(buf)));
const b64dec = s => Uint8Array.from(atob(s), c => c.charCodeAt(0));
async function fingerprint() {
  const msg = $('fpMsg');
  if (!window.PublicKeyCredential || !window.isSecureContext) return say(msg, 'This page cannot use the fingerprint sensor here. Open it over https in Chrome on Android.', 'bad');
  try {
    if (!(await PublicKeyCredential.isUserVerifyingPlatformAuthenticatorAvailable())) return say(msg, 'No fingerprint or screen lock is set up on this phone.', 'bad');
    if (device && !channel) await open(); // quietly reconnect after a drop
    if (!channel) return say(msg, 'Connect to the INDA computer first (press Connect).', 'bad');
    say(msg, 'Touch the fingerprint sensor…');
    const challenge = crypto.getRandomValues(new Uint8Array(32)), saved = localStorage.getItem(FP_KEY);
    if (!saved) { // first time on this phone: registering also asks for the finger once
      const cred = await navigator.credentials.create({ publicKey: {
        challenge, rp: { name: 'EkBharat Armoury Scanner' },
        user: { id: crypto.getRandomValues(new Uint8Array(16)), name: 'scanner', displayName: 'Scanner' },
        pubKeyCredParams: [{ type: 'public-key', alg: -7 }, { type: 'public-key', alg: -257 }],
        authenticatorSelection: { authenticatorAttachment: 'platform', userVerification: 'required', residentKey: 'discouraged' }, timeout: 60000 } });
      localStorage.setItem(FP_KEY, b64enc(cred.rawId));
    } else {
      await navigator.credentials.get({ publicKey: { challenge, allowCredentials: [{ type: 'public-key', id: b64dec(saved) }], userVerification: 'required', timeout: 60000 } });
    }
    await channel.writeValueWithResponse(new TextEncoder().encode(FP_OK));
    navigator.vibrate?.(60);
    say(msg, 'Fingerprint detected successfully. The computer has been told.', 'ok');
  } catch (e) {
    if (e.name !== 'NotAllowedError') localStorage.removeItem(FP_KEY); // a stale registration is created again next time
    say(msg, e.name === 'NotAllowedError' ? 'Fingerprint not read (cancelled or timed out). Try again.' : 'Fingerprint failed: ' + e.message, 'bad');
  }
}
$('fpBtn').onclick = fingerprint;

function stopCam() { clearInterval(timer); stream?.getTracks().forEach(t => t.stop()); stream = null; $('camBtn').textContent = 'Start camera'; }
$('camBtn').onclick = async () => {
  if (stream) return stopCam();
  if (!('BarcodeDetector' in window)) return say($('scanMsg'), 'This browser cannot scan. Use Chrome on Android, or type the Asset ID.', 'bad');
  try {
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
    $('cam').srcObject = stream; await $('cam').play(); $('camBtn').textContent = 'Stop camera';
    const det = new BarcodeDetector({ formats: ['code_128'] });
    timer = setInterval(async () => { try { const f = await det.detect($('cam')); if (f[0]) send(f[0].rawValue); } catch { } }, 250);
  } catch { say($('scanMsg'), 'Camera not available. Allow camera access.', 'bad'); }
};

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
if ('serviceWorker' in navigator) navigator.serviceWorker.register('sw.js').catch(() => { });
