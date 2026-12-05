# DriveGit Docs Site Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a Starlight documentation site in `website/` (landing page + user guide + architecture + read-the-code) and deploy it to GitHub Pages on every push to `main`.

**Architecture:** A standalone Astro/Starlight project inside the repo at `website/`, statically built with `base: '/DriveGit'` so it serves correctly from `https://magnumopus161.github.io/DriveGit/`. Existing markdown docs move into the site's content collection; a GitHub Actions workflow (`withastro/action` + `actions/deploy-pages`) builds and deploys on push to `main`.

**Tech Stack:** Node 24 / npm, Astro 5, `@astrojs/starlight`, `@astrojs/mdx`, GitHub Actions, GitHub Pages.

**Spec:** `docs/superpowers/specs/2026-12-06-drivegit-docs-site-design.md`

## Global Constraints

- Repo: `https://github.com/magnumopus161/DriveGit` (branch `main`, remote `origin` already configured).
- Deployed URL: `https://magnumopus161.github.io/DriveGit/` → `site: 'https://magnumopus161.github.io'`, `base: '/DriveGit'` in `astro.config.mjs`.
- Package manager: **npm**; Node >= 20 (Node 24 installed).
- UI chrome in English. `architecture.md` content is Vietnamese and stays Vietnamese; guide and read-the-code are English and stay English.
- Docs are **moved**, not copied. `docs/read-the-code.html` is deleted (site supersedes it).
- No Svelte islands, no i18n, no custom domain, no changes to DriveGit C# source.
- No secrets in commits. Commit style follows the repo: Conventional Commits (`feat:`, `docs:`, `ci:`, `chore:`).

---

## File Structure

```
website/
  package.json            # npm scripts + deps (astro, @astrojs/starlight, @astrojs/mdx)
  package-lock.json       # committed lockfile (required by withastro/action)
  astro.config.mjs        # site/base, Starlight options (sidebar, social, customCss), mdx
  tsconfig.json           # extends astro strict config
  src/
    content.config.ts     # docs collection: docsLoader + docsSchema
    content/docs/
      index.mdx           # landing page (splash template, hero, card grid)
      guide.md            # moved from docs/user-guide.md
      architecture.md     # moved from docs/architecture.md
      read-the-code.md    # moved from docs/read-the-code.md
    styles/custom.css     # accent color overrides (dark + light)
.github/workflows/deploy-docs.yml  # build website/ and deploy to Pages
```

---

### Task 1: Scaffold the Starlight project in `website/`

**Files:**
- Create: `website/package.json` (via `npm init`, then edited)
- Create: `website/package-lock.json` (via `npm install`)
- Create: `website/astro.config.mjs`
- Create: `website/tsconfig.json`
- Create: `website/src/content.config.ts`
- Create: `website/src/content/docs/index.md`
- Modify: `.gitignore` (ignore node_modules and build output)

**Interfaces:**
- Consumes: nothing.
- Produces: a buildable Starlight project at `website/` with `npm run build`; the site/base constants (`https://magnumopus161.github.io`, `/DriveGit`) that every later task relies on.

- [ ] **Step 1: Create the project folder and initialize npm**

Run (from repo root):
```powershell
New-Item -ItemType Directory -Path website
```
Run in `website/`:
```powershell
npm init -y
npm install astro @astrojs/starlight @astrojs/mdx
```
Expected: `package.json` and `package-lock.json` created, `node_modules/` installed, no errors.

- [ ] **Step 2: Edit `website/package.json`**

Replace its contents with (keep the `dependencies` block that `npm install` wrote):
```json
{
  "name": "drivegit-website",
  "type": "module",
  "version": "0.0.1",
  "private": true,
  "scripts": {
    "dev": "astro dev",
    "build": "astro build",
    "preview": "astro preview",
    "astro": "astro"
  }
}
```
Then re-add dependencies if you overwrote them:
```powershell
npm install
```
Expected: `package.json` keeps `astro`, `@astrojs/starlight`, `@astrojs/mdx` under `dependencies`.

- [ ] **Step 3: Write `website/astro.config.mjs`**

```js
// @ts-check
import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';
import mdx from '@astrojs/mdx';

export default defineConfig({
  site: 'https://magnumopus161.github.io',
  base: '/DriveGit',
  integrations: [
    starlight({
      title: 'DriveGit',
      description: 'Version control without the Git headache.',
    }),
    mdx(),
  ],
});
```

- [ ] **Step 4: Write `website/src/content.config.ts`**

```ts
import { defineCollection } from 'astro:content';
import { docsLoader } from '@astrojs/starlight/loaders';
import { docsSchema } from '@astrojs/starlight/schema';

export const collections = {
  docs: defineCollection({ loader: docsLoader(), schema: docsSchema() }),
};
```

- [ ] **Step 5: Write `website/tsconfig.json`**

```json
{
  "extends": "astro/tsconfigs/strict",
  "include": [".astro/types.d.ts", "**/*"],
  "exclude": ["dist"]
}
```

- [ ] **Step 6: Write a placeholder `website/src/content/docs/index.md`**

```md
---
title: DriveGit
description: Version control without the Git headache.
---
```

- [ ] **Step 7: Ignore build output**

Append to the repo-root `.gitignore`:
```
# Website
node_modules/
website/dist/
website/.astro/
```

- [ ] **Step 8: Verify the build**

Run in `website/`:
```powershell
npm run build
```
Expected: exits 0 (`✓ Completed` / page built messages). Then:
```powershell
Test-Path dist\index.html
```
Expected: `True`.

- [ ] **Step 9: Commit**

```powershell
$env:GIT_MASTER='1'; git add .gitignore website/package.json website/package-lock.json website/astro.config.mjs website/tsconfig.json website/src
$env:GIT_MASTER='1'; git commit -m "feat: scaffold Starlight docs site"
```

---

### Task 2: Landing page and theme

**Files:**
- Create: `website/src/content/docs/index.mdx` (replaces `index.md`)
- Create: `website/src/styles/custom.css`
- Modify: `website/astro.config.mjs` (add `social` and `customCss`)

**Interfaces:**
- Consumes: project from Task 1.
- Produces: landing route `/` (splash template with hero and 4 feature cards), accent theme via `src/styles/custom.css`.

- [ ] **Step 1: Replace the placeholder index**

Run in `website/`:
```powershell
Remove-Item src\content\docs\index.md
```
Create `website/src/content/docs/index.mdx`:
```mdx
---
title: DriveGit
description: Version control without the Git headache - local history synced through Google Drive.
template: splash
hero:
  tagline: Version control without the Git headache. Your code is versioned locally and synced through Google Drive - no Git server, no GitHub account required.
  actions:
    - text: Read the guide
      link: guide/
      icon: right-arrow
    - text: View on GitHub
      link: https://github.com/magnumopus161/DriveGit
      icon: external
      variant: minimal
---

import { Card, CardGrid } from '@astrojs/starlight/components';

<CardGrid>
  <Card title="Versioned locally" icon="pencil">
    Every commit lives in <code>.drivegit/</code> on your machine - full history, no server.
  </Card>
  <Card title="Synced through Drive" icon="rocket">
    Push and pull through your own Google Drive folder. No Git hosting needed.
  </Card>
  <Card title="Files stay visible" icon="document">
    Your project files remain normal files in Drive, readable outside DriveGit.
  </Card>
  <Card title="Git-style commands" icon="star">
    <code>add</code>, <code>commit</code>, <code>status</code>, <code>push</code>, <code>pull</code>, <code>remote</code> - a familiar workflow.
  </Card>
</CardGrid>
```

- [ ] **Step 2: Write `website/src/styles/custom.css`**

```css
/* Dark theme (Starlight default). */
:root {
  --sl-color-accent-low: #10233f;
  --sl-color-accent: #2f6fed;
  --sl-color-accent-high: #b9ccff;
}

/* Light theme. */
:root[data-theme='light'] {
  --sl-color-accent-low: #c5d6ff;
  --sl-color-accent: #1f4fd8;
  --sl-color-accent-high: #0f2456;
}
```

- [ ] **Step 3: Wire theme and GitHub link into `website/astro.config.mjs`**

Replace the `starlight({...})` block with:
```js
    starlight({
      title: 'DriveGit',
      description: 'Version control without the Git headache.',
      social: [
        { icon: 'github', label: 'GitHub', href: 'https://github.com/magnumopus161/DriveGit' },
      ],
      customCss: ['./src/styles/custom.css'],
    }),
```

- [ ] **Step 4: Verify build and visual check**

Run in `website/`:
```powershell
npm run build
```
Expected: exits 0. (If a Card `icon` name is rejected, the error names it - replace with a valid icon from https://starlight.astro.build/reference/icons/ and rebuild.)
Then:
```powershell
npm run preview
```
Open `http://localhost:4321/DriveGit/` and confirm: splash hero with two buttons, 4 cards, blue accent, GitHub icon in header. Stop the preview server afterwards.

- [ ] **Step 5: Commit**

```powershell
$env:GIT_MASTER='1'; git add -A website/src/content/docs website/src/styles website/astro.config.mjs
$env:GIT_MASTER='1'; git commit -m "feat: add landing page and docs theme"
```

---

### Task 3: Migrate the existing docs into the site

**Files:**
- Move: `docs/user-guide.md` → `website/src/content/docs/guide.md` (+ frontmatter, link fixes)
- Move: `docs/architecture.md` → `website/src/content/docs/architecture.md` (+ frontmatter, link fixes)
- Move: `docs/read-the-code.md` → `website/src/content/docs/read-the-code.md` (+ frontmatter, link fixes)
- Delete: `docs/read-the-code.html`
- Modify: `website/astro.config.mjs` (sidebar)

**Interfaces:**
- Consumes: config and theme from Tasks 1-2.
- Produces: routes `/guide/`, `/architecture/`, `/read-the-code/` and the sidebar navigation.

- [ ] **Step 1: Move the files with git**

```powershell
$env:GIT_MASTER='1'; git mv docs/user-guide.md website/src/content/docs/guide.md
$env:GIT_MASTER='1'; git mv docs/architecture.md website/src/content/docs/architecture.md
$env:GIT_MASTER='1'; git mv docs/read-the-code.md website/src/content/docs/read-the-code.md
$env:GIT_MASTER='1'; git rm docs/read-the-code.html
```

- [ ] **Step 2: Frontmatter for `guide.md`**

Remove the first line `# DriveGit User Guide` and prepend:
```md
---
title: User Guide
description: Build, set up, and use DriveGit.
---
```

- [ ] **Step 3: Frontmatter for `architecture.md`**

Remove the first line `# Kiến trúc DriveGit & giải thích từng method` and prepend:
```md
---
title: Kiến trúc DriveGit
description: Kiến trúc tổng quan và giải thích từng method trong codebase DriveGit.
---
```

- [ ] **Step 4: Fix cross-links in `architecture.md`**

- `[`docs/read-the-code.md`](read-the-code.md)` (2 occurrences) → `[`Read the Code`](../read-the-code/)`
- `[`docs/manual-test-phase2-setup.md`](manual-test-phase2-setup.md)` → `[`User Guide`](../guide/)` (that file was renamed to `user-guide.md`)
- The two links into `docs/superpowers/plans/...` → keep the text but point at GitHub, e.g. `https://github.com/magnumopus161/DriveGit/blob/main/docs/superpowers/plans/2026-12-05-drivegit.md` and `.../2026-12-06-drivegit-phase2.md`

- [ ] **Step 5: Frontmatter and links for `read-the-code.md`**

Remove the first line `# Read the Code: DriveGit` and prepend:
```md
---
title: Read the Code
description: How DriveGit was built, commit by commit, with the architecture at HEAD.
---
```
Then change `[`docs/architecture.md`](architecture.md)` → `[`Architecture`](../architecture/)`.

- [ ] **Step 6: Add the sidebar to `website/astro.config.mjs`**

Inside `starlight({...})`, after `customCss`:
```js
      sidebar: [
        { label: 'User Guide', slug: 'guide' },
        { label: 'Architecture', slug: 'architecture' },
        { label: 'Read the Code', slug: 'read-the-code' },
      ],
```

- [ ] **Step 7: Verify the build and the migrated links**

Run in `website/`:
```powershell
npm run build
```
Expected: exits 0.
```powershell
Test-Path dist\guide\index.html, dist\architecture\index.html, dist\read-the-code\index.html
```
Expected: `True` three times.
```powershell
Get-ChildItem dist -Recurse -Filter *.html | Select-String -Pattern 'href="(architecture|read-the-code|manual-test-phase2-setup)\.md"'
```
Expected: no output (no links to moved markdown files left).
Also confirm the landing hero button works: in `dist/index.html` the guide link is `href="guide/"`.

- [ ] **Step 8: Commit**

```powershell
$env:GIT_MASTER='1'; git add -A docs website/src/content/docs website/astro.config.mjs
$env:GIT_MASTER='1'; git commit -m "docs: move guides into Starlight site"
```

---

### Task 4: GitHub Pages deployment

**Files:**
- Create: `.github/workflows/deploy-docs.yml`

**Interfaces:**
- Consumes: the buildable site from Tasks 1-3.
- Produces: automatic deploy to `https://magnumopus161.github.io/DriveGit/` on every push to `main`.

- [ ] **Step 1: Write `.github/workflows/deploy-docs.yml`**

```yaml
name: Deploy docs to GitHub Pages

on:
  push:
    branches: [main]
  workflow_dispatch:

permissions:
  contents: read
  pages: write
  id-token: write

jobs:
  build:
    runs-on: ubuntu-latest
    steps:
      - name: Checkout
        uses: actions/checkout@v7
      - name: Install, build, and upload site
        uses: withastro/action@v6
        with:
          path: website
  deploy:
    needs: build
    runs-on: ubuntu-latest
    environment:
      name: github-pages
      url: ${{ steps.deployment.outputs.page_url }}
    steps:
      - name: Deploy to GitHub Pages
        id: deployment
        uses: actions/deploy-pages@v5
```

- [ ] **Step 2: Enable Pages with the GitHub Actions source**

```powershell
gh api --method POST repos/magnumopus161/DriveGit/pages -f build_type=workflow
```
Expected: JSON containing `"build_type": "workflow"`. If it errors with 409 (already enabled), check instead:
```powershell
gh api repos/magnumopus161/DriveGit/pages
```

- [ ] **Step 3: Commit and push**

```powershell
$env:GIT_MASTER='1'; git add .github/workflows/deploy-docs.yml
$env:GIT_MASTER='1'; git commit -m "ci: deploy docs site to GitHub Pages"
$env:GIT_MASTER='1'; git push
```

- [ ] **Step 4: Verify the workflow run**

```powershell
$id = gh run list --limit 1 --json databaseId --jq '.[0].databaseId'
gh run watch $id --exit-status
```
Expected: run finishes with success (`build` then `deploy` jobs green).

- [ ] **Step 5: Verify the live site**

```powershell
(Invoke-WebRequest -UseBasicParsing https://magnumopus161.github.io/DriveGit/).StatusCode
```
Expected: `200` (may take a minute after deploy; retry once if 404).
