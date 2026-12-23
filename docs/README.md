# TaskbarMeter promotional website

This folder contains the bilingual TaskbarMeter landing page (English by default, with Turkish available). It uses the five genuine screenshots stored in the repository's `Caps/` folder.

## Preview locally

From the repository root, copy the screenshots into the website folder, then open `docs/index.html`:

```powershell
Copy-Item -Recurse -Force .\Caps .\docs\Caps
```

No website build step is required.

## Publish with GitHub Pages

After merging this website into `main`:

1. Open repository **Settings → Pages**.
2. Under **Build and deployment → Source**, select **GitHub Actions**.
3. The `Deploy TaskbarMeter website` workflow copies the real screenshots into the site artifact and publishes the `docs/` folder automatically after changes reach `main`.
4. The expected site address is `https://hasantahsindagli.github.io/taskbar11/`.

You can also start the workflow manually from the repository's **Actions** tab.

The promotional website is separate from the application source and does not alter the Windows application build.
