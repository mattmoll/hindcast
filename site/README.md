# hindcast.io — landing page

Static, no build step, one file. Deploys to Cloudflare Pages (free tier).

## Before deploying

1. **Wire the waitlist form.** Create a (free) Buttondown account, then in
   `index.html` replace `BUTTONDOWN_USERNAME` in the form `action` with your
   Buttondown username (Buttondown → Settings → Embedding shows the exact URL).
   Until then, submissions go nowhere.
2. Optional: preview locally — just open `index.html` in a browser, or
   `npx serve site` from the repo root.

## Deploy to Cloudflare Pages

1. Cloudflare dashboard → **Workers & Pages → Create → Pages →
   Connect to Git** → select `mattmoll/hindcast`.
2. Build settings:
   - Framework preset: **None**
   - Build command: *(leave empty)*
   - Build output directory: **site**
3. Deploy. You get `<project>.pages.dev` immediately.
4. **Custom domain:** in the Pages project → Custom domains → add
   `hindcast.io`. DNS is already on Cloudflare, so it wires up automatically
   (add `www.hindcast.io` too and let it redirect).

Every push to `main` redeploys the site automatically from then on.

## Post-deploy checklist

- [ ] Form submits to Buttondown (test with a real email)
- [ ] `hindcast.io` resolves with HTTPS
- [ ] OG preview looks right (paste the URL in an X DM to yourself)
- [ ] Add the URL to: X bios (@MattCodeJourney + @hindcasthq), GitHub repo
      description, YouTube channel links
