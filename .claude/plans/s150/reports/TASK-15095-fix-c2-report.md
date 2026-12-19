TASK-15095-FIX-C2-REPORT

The toast race is fixed in the shared Drawer. Fact 9b is un-skipped and green. Vitest is 1676 passed, 0 skipped, which is 1674 plus my 2 new Drawer tests. The tree is clean and the diff guard against `38f1fdb6` prints nothing.

**Change**
- `frontend/src/components/ui/Drawer.tsx:59-61`: the Escape branch now has two checks.
  - `if (e.defaultPrevented) return` stays.
  - New: `if ((e.target as Element).closest('[role="dialog"]') !== drawerRef.current) return`, with a one-line comment saying why.
- Escape therefore closes only the layer the user is in. It never closes the drawer from inside a nested dialog.
- Commits `1d148111` and `887a236d`. The first had a Drawer test that could never fail; the second replaced it with proper pins.

**Host check**
- The three hosts are `SkemaDayPanel.tsx:272`, `PersonDrawer.tsx:667` and `UnitDrawer.tsx:92`.
- A plain Escape on the drawer itself still closes it: the existing "Escape-to-close" test is green, and the full suite is green.
- No drawer hosts another drawer. These are the only three non-test `<Drawer>` uses and none renders inside another.
- I pinned what a nested drawer does anyway. Escape from inside it closes only the inner one, because the inner drawer handles it and stops propagation.

**Pins**
- `Drawer.test.tsx`: an Escape from inside a nested dialog, left unmarked, does not close the drawer (F).
- `Drawer.test.tsx`: a drawer nested in a drawer closes alone on Escape; the outer stays open (R).
- `PersonDrawer.flexCapException.test.tsx`: `(9b)` is un-skipped and relabelled F. The skip comment is removed.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, tree restored after each)
- New nested-dialog check removed. Red: the Drawer nested-dialog fact and `(9b)`.
- L-5, the `defaultPrevented` line removed. Red: only the Drawer `defaultPrevented` fact.
  - Facts 8 and 9 no longer turn red from L-5, because the nested-dialog check also ignores their Escape (it comes from inside the confirm dialog).
  - They stay covered by the check, which is itself pinned by the nested-dialog fact above.
  - Fact 14 in the Drawer file is now the only pin that tells the two checks apart.

**Gate** (through the shared lock)
- `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e`: all exit 0.
- `npm run build`: exit 0.
- `npx vitest run`: 125 files, 1676 passed, 0 skipped.