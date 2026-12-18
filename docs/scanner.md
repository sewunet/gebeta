# Scanning from the browser: Gebeta Scan

A web page cannot reach a scanner. **Gebeta Scan** is a small program on each PC that has one; with it, every place that takes attachments (letters,
supplier invoices, contracts) has a **Scan** button. Pages appear as they are scanned, can be removed or put in another order, and are attached as one
PDF, kept in the files database like any other attachment. Without the program, files are attached as before.

| | Scanners it reaches |
|---|---|
| Windows 10 and 11, 64-bit | Any with a Windows driver (WIA or TWAIN), by USB or network; network scanners that speak eSCL / AirScan |
| Linux desktop (with GTK 3) | Those SANE supports, if `libsane` is installed; eSCL / AirScan |
| Mac | Not packaged |

## Installing

1. Build the packages: `deploy/scanner/build.sh` writes `GebetaScan-win-x64.zip` and `GebetaScan-linux-x64.tar.gz` to `artifacts/scanner/`.
2. On the PC, install the scanner's own driver first.
3. Windows: unpack the zip, run `Install.cmd` and type the address of Gebeta as it stands in the browser. For many PCs: `Install.cmd https://erp.example.et`.
   Linux: `./GebetaScan install https://erp.example.et`.
4. In Gebeta, open a letter, press **Scan**. The browser may ask for permission to reach devices on this computer: allow it.

It installs for the signed-in user, without an administrator, and starts when they sign in. Run it again to update it, or with another address to add one.
`Uninstall.cmd` removes it. `Find scanners.cmd` lists what it finds, to tell a driver problem from a browser problem. The program is not signed with a
certificate, so Windows SmartScreen may warn the first time.

**Gebeta should be on https.** Chrome and Edge let a page reach programs on the PC only from a secure address. Administrators can give the permission for
everyone with the policy `LocalNetworkAccessAllowedForUrls`.

## Safety

- It listens on `127.0.0.1:18622` only: no other computer can reach it.
- Any website a user opens could call that address, so it answers only pages whose address it was installed with, and refuses any other host name.
- It keeps nothing: pages go to the browser tab, and to Gebeta only when the user presses Attach. No password or token passes through it.

## For developers

`src/Tools/Gebeta.Scanner`; the browser side is `web/src/lib/scan.ts` and `web/src/app/ScanDialog.tsx`. `GebetaScan --demo http://localhost:5173` runs
it with a scanner made of two pictures. `GET /scanners` lists; `POST /scan` answers with one JSON object per line, a page each, then `done` or an
`error` code that the web app has words for (`scan.errors`). The browser makes the PDF.

The scanning is [NAPS2.Sdk](https://www.naps2.com/sdk) (LGPL 2.1), shipped as separate DLLs. Do not add `NAPS2.Sane.Binaries` (GPL) or
`NAPS2.Images.ImageSharp` (its ImageSharp version has known vulnerabilities, and a licence that is not free for every company).
