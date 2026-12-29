# EkBharat Armoury Scanner

Tiny static site (no build, no framework) for Vercel. On a phone it
1. **scans** a weapon's Code 128 barcode and hands the Asset ID to INDA, whose desktop app opens that weapon's record;
2. **generates / prints** Code 128 labels for Asset IDs (same format INDA prints).

## How it reaches INDA (offline rules stay intact)
Over **Bluetooth LE**, no network and no cable. While a user is signed in, the INDA desktop app advertises one write-only Bluetooth
service (`8f6f1b00-4e0a-4d1e-9c3b-3a7d5e1c0001`); Windows requires a paired (encrypted) link before it accepts a write. The phone page writes the scanned
Asset ID to it (Web Bluetooth) and the desktop app opens that weapon for the signed-in user. INDA's API is untouched (loopback only) and nothing
is sent to the internet; the page only loads from Vercel.

Needs Chrome on Android (Web Bluetooth + BarcodeDetector). Other browsers can still generate labels.

## Deploy
`vercel --prod` from this folder (static, no settings). Third-party code: `vendor/JsBarcode.code128.min.js` (JsBarcode 3.11.6, MIT).

## Connecting the scanner to INDA (for anyone who pulls this repo)
1. Build and start INDA (Desktop + API) on a Windows 10/11 PC **with Bluetooth on**. Sign in.
2. On an **Android phone with Chrome**, open https://ekbharat-armoury-scanner.vercel.app (or deploy this `scanner/` folder to your own Vercel project and open that).
3. In INDA open **Daily weapon issue** (Scan & Issue / Scan & Return) or **Scan a weapon**. Press **Scan with phone**.
4. On the phone press **Connect**, pick the PC and accept the pairing. The camera opens by itself; scan the weapon barcode (print them from **Current stock -> Print barcodes**).
5. If the camera opens but INDA does not react ("Live link missing"): forget the PC in the phone's Bluetooth settings and press Connect again.
The scan request lasts 3 minutes, is single-use and is tied to the signed-in user. The phone only sends the Asset ID; nothing goes over the internet.
