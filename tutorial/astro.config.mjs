import starlight from '@astrojs/starlight';
import { defineConfig } from 'astro/config';

export default defineConfig({
  server: { port: 4421 },
  integrations: [
    starlight({
      title: 'Falcon Assure Academy',
      logo: { src: './src/assets/badge.svg' },
      favicon: '/falcon-icon.svg',
      sidebar: [
        { label: 'Falcon Application', link: process.env.APP_URL ?? 'http://localhost:5273/app' },
        { label: 'Getting started', link: '/getting-started/' },
        { label: 'Use cases', items: [{ autogenerate: { directory: 'use-cases' } }] },
        { label: 'Roles', items: [{ autogenerate: { directory: 'roles' } }] },
        { label: 'AI features', link: '/ai-features/' },
      ],
    }),
  ],
});
