# Gebeta product website

A static site in English (`index.html`) and Amharic (`am.html`), with no dependencies.

    node website/build.mjs      # writes website/dist, ready for any web server
    python3 -m http.server 5180 --bind 127.0.0.1 -d website/dist      # see it at http://localhost:5180

- `site.json`: web address, phone, e-mail, Telegram and address. Empty ones are left out; with none, the contact section says they are to come.
- `src/content.mjs`: every text, `[English, Amharic]`. State only what Gebeta does today.
- `src/site.js`: the salary calculator. Its tax table repeats `IncomeTaxTable.cs` of Payroll: change both together.
- Figures in `stats`: counted, never estimated. The build counts modules and texts; count screens, documents and tests again before changing them.
- The order to try repeats the 10% service charge and 15% VAT of the Restaurant module.
- Colours: the navy `#0f3b5f` and gold `#d9a441` of the Gebeta mark, and shades of them. Animations stop for visitors who ask for less motion.
- `src/icons.mjs`: the icons of the app's menu, copied from Lucide (ISC license, `src/icons.LICENSE`).
- `src/img`: screens of the demo company (`docs/demo-data.md`), one per language.

![The site in English](../docs/images/website-en.jpg)

![The site in Amharic](../docs/images/website-am.jpg)
