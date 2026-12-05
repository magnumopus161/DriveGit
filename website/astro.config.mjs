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
      social: [
        { icon: 'github', label: 'GitHub', href: 'https://github.com/magnumopus161/DriveGit' },
      ],
      customCss: ['./src/styles/custom.css'],
      sidebar: [
        { label: 'User Guide', slug: 'guide' },
        { label: 'Architecture', slug: 'architecture' },
        { label: 'Read the Code', slug: 'read-the-code' },
      ],
    }),
    mdx(),
  ],
});
