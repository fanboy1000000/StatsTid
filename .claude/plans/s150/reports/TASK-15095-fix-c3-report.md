TASK-15095-FIX-C3-REPORT

All four items are in, in commit `8466c19e` on top of `887a236d`. Vitest is 1679 passed (1676 plus 3 new tests), 0 skipped. The tree is clean and the diff guard against `38f1fdb6` prints nothing.

**1. The removal panel handles its own Escape**
- `frontend/src/pages/admin/editPerson/DangerSection.tsx`: a new `handlePanelKeyDown` is wired as `onKeyDown` on both panels, the confirm step and the reassign step. On Escape it calls `preventDefault()`, and calls the existing `reset()` only when `!busy`. The drawer stays open in both cases.
- Pins, in `PersonDrawer.flexCapException.test.tsx`:
  - `(16)`: confirm-step Escape closes the panel and the drawer's `onClose` is not called.
  - `(17)`: the same for the reassign step, reached through a 409 with a gap list.
  - `(18)`: Escape while the removal request is in flight leaves the panel in place, and then the held answer shows.
- Mutations:
  - Handler removed from both panels: `(16)` and `(17)` go red.
  - The busy guard removed (`reset()` unconditionally): `(18)` goes red.
- `(18)` is not red under the handler-removed mutation, because without a handler nothing happens either way. That is why it has its own mutation.
- The existing `LifecycleSections` tests stay green.

**2. Combined mutation**
- Removing both Drawer checks at the head turns six tests red: `(8)`, `(9)`, `(9b)`, `(16)`, `(17)` and `(18)`.
- `(16)` to `(18)` also go red here: with no Drawer checks, an Escape from inside the panel now reaches `onClose`.

**3. Drawer comment**
- `Drawer.tsx:61` gains the line saying that content portalled out of the drawer without a dialog role is ignored too, and that Radix menus and selects mark their own Escape.

**4. Labelling**
- `(9b)` now reads "(9b) F: …".
- The header comment of the drawer test file lists the facts in file order.
- The Drawer file's two pins are renamed "Drawer-D1: the defaultPrevented check" and "Drawer-D2: the nested-dialog check", so neither can be confused with the drawer file's `(14)`.

**Gate** (through the shared lock)
- `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e`: all exit 0.
- `npm run build`: exit 0.
- `npx vitest run`: 125 files, 1679 passed.