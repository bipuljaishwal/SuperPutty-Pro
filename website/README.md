# Public website maintenance

The public SuperPutty Pro website is generated from this directory and deployed by `.github/workflows/pages.yml`.

## Where to edit

| Public content | Source of truth |
|---|---|
| Product copy, features, download links and FAQ | `website/index.html` |
| Visual design and responsive layout | `website/assets/styles.css` |
| Navigation and reveal behavior | `website/assets/app.js` |
| Brand icon | `website/assets/app-icon.svg` |
| Privacy policy page layout | `website/privacy.html` |
| Privacy policy content | `PRIVACY.md` at the repository root |
| Release version shown on the page | `SuperPutty/Properties/AssemblyInfo.cs` |

The standalone privacy policy page (`privacy.html`) is generated directly from `PRIVACY.md` and intentionally kept off the homepage; do not duplicate privacy edits into `website/index.html` or `website/privacy.html`.

## Preview locally

```powershell
pwsh packaging\website\build-site.ps1 -OutputDir _site
```

Open `_site\index.html` in a browser. The generated `_site` directory is temporary and is ignored by Git.

## Publish

Push the source files to `master`, or run the **Deploy product website** workflow manually in GitHub Actions. The workflow builds `_site`, uploads it as a Pages artifact, and publishes:

`https://bipuljaishwal.github.io/SuperPutty-Pro/`
