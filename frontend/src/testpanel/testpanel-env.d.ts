// The compile-time gate (vite.config.ts): `command === 'serve' && mode === 'testpanel'`. A literal
// `false` in every production build, whatever its mode, and in vitest. Declaration only.
declare const __TESTPANEL__: boolean
