# DriveGit Docs Site - Design

**Date:** 2026-12-06
**Status:** Approved (chat review), pending spec review
**Scope:** Create a documentation website for DriveGit and deploy it to GitHub Pages.

## Goal

Give DriveGit a public documentation site: a landing page that explains the app,
plus the existing docs (user guide, architecture, read-the-code) rendered as
navigable pages with search and a sidebar.

## Non-goals

- Interactive demos / Svelte islands (deferred; Astro can host them later).
- Versioned docs, i18n, custom domain.
- Changing DriveGit source code.

## Stack decision

**Astro + Starlight**, managed with npm, in a new `website/` folder.

Alternatives considered:

- **SvelteKit** - app framework, not a docs framework: markdown pipeline
  (mdsvex), sidebar, TOC, and search must be assembled by hand, plus
  `adapter-static` for GitHub Pages. More work, no docs-specific benefit.
- **VitePress** - valid lightweight alternative, but Starlight is
  markdown-native, ships Pagefind search out of the box, and can embed Svelte
  components later if interactivity is needed.

Toolchain available on the dev machine: Node 24, npm 11, pnpm 12 (npm is used
for contributor/CI universality).

## Site structure

`website/` project:

- `/` - landing page (Starlight splash template): hero with app name and
  tagline, Quick start CTA, feature cards (local versioning, Google Drive
  sync, no Git server needed), install snippet.
- `/guide/` - from `docs/user-guide.md`.
- `/architecture/` - from `docs/architecture.md`.
- `/read-the-code/` - from `docs/read-the-code.md`.

Sidebar is manually ordered. Starlight built-in Pagefind search is enabled.

## Content migration

- The three markdown files move into `website/src/content/docs/` with
  Starlight frontmatter (`title`, `description`) added.
- `docs/` afterwards keeps only internal working notes
  (`docs/superpowers/...`).
- `docs/read-the-code.html` is dropped: the site supersedes it.
- Site language is English, matching existing docs.

## Theme

- Dark mode by default, accent color derived from the app, text-based
  "DriveGit" logo.
- No i18n in this phase.

## Deployment (GitHub Pages)

- `.github/workflows/deploy-docs.yml`: on push to `main` (and manual
  dispatch) build `website/` and deploy with GitHub Actions
  (`withastro/action` + `actions/deploy-pages`).
- `astro.config.mjs` sets `site` and `base` for the GitHub Pages URL
  (e.g. `https://<user>.github.io`, base `/DriveGit`), so assets resolve under
  the subpath.
- Preconditions: the repo is pushed to GitHub and Pages is enabled with
  source "GitHub Actions". The repo currently has no remote - the user must
  provide the GitHub repo before the workflow can run.

## Verification

- `npm run build` passes in `website/`.
- `npm run preview` renders landing page and all doc pages.
- Internal links resolve; build also verified with the configured `base`
  path.
