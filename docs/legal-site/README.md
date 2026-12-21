# LUDORA — Single-File Static Legal Website (`docs/legal-site/index.html`)

100% self-contained single HTML file (inline CSS + progressive JS, zero external dependencies) containing Overview & Support, Privacy Policy, Terms of Service, and Account Deletion for Google Play Console and Google Cloud OAuth compliance.

## File to Upload (Only 1 File Needed)
- `index.html` — Complete standalone website (`~32 KB`)

## Live URL Mapping (Once Uploaded to `https://emperorsmartsolutions.com/ludora/index.html`)
- **Homepage / App Website:** `https://emperorsmartsolutions.com/ludora/`
- **Privacy Policy URL (Google Play + OAuth):** `https://emperorsmartsolutions.com/ludora/#privacy`
- **Terms of Service URL (Google OAuth):** `https://emperorsmartsolutions.com/ludora/#terms`
- **Account Deletion URL (Google Play Data Safety):** `https://emperorsmartsolutions.com/ludora/#delete-account`

*(All four sections remain directly readable in static HTML without JavaScript so automated Google Play crawlers and human reviewers always see the complete Privacy Policy and Account Deletion instructions.)*

## Fast Free HTTPS Hosting Options (Pick Any One)
1. **Hostinger (Your Existing Domain):** Upload `index.html` into `public_html/ludora/index.html`.
2. **Cloudflare Pages:** Drag-and-drop `docs/legal-site/` in Cloudflare Dashboard -> Workers & Pages -> Create -> Direct Upload.
3. **Vercel:** Run `vercel deploy docs/legal-site --prod`.
4. **GitHub Pages:** Publish `index.html` on a public repo branch.
