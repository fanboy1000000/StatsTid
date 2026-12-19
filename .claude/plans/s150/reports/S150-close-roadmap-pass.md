# S150 close: the ROADMAP pass (three backlog bullets S150 made stale)

*Drafted by the `planner` (Opus 5.5) on 2026-12-19 against master `76f34060`, for the Orchestrator to review and apply. Nothing is applied: no tracked file is touched.*

## In plain words

Three bullets in `ROADMAP.md`'s "Correctness / domain" backlog (`:341`, `:342`, `:347`) were written in S148 as work for "the S1-9 reader" or "S150". S150 has now built most of it. The backlog's rule is "delete the row when done" (`ROADMAP.md:145-146`):
- a bullet whose points are all done is deleted, and this file says where its done-ness is recorded;
- a bullet with points still open is rewritten to keep only those, with a dated note naming what S150 built.

## Point by point

| Bullet | Point | Status at `76f34060` | Evidence |
|---|---|---|---|
| `:341` customs reader | (a) a day on a wrong future date that has not started cannot be undone | **Done**: void (TASK-15011, TASK-15014) | `CustomaryDayEndpoints.cs:20-21`; `CustomaryDayVoidTests` (CI-W1) |
| | (b) a day already in force, stopped at a wrong future date, cannot be corrected; a stop at 9999-12-31 can never be reinstated | **Open** | `CustomaryDayEndpoints.cs:266-269`, `:384-388`, `:441-444` |
| | (c) the reader must define precedence (the overlap key is form-exact and leaves out `kind`) | **Done**: `CustomaryDayPrecedence.Select` (TASK-15010) | `CustomaryDay.cs:28-40`; `CustomaryDayPrecedenceTests` |
| `:342` HR-facts reader | (1) a clock-time custom with no office hours behind it | **Done**: refused at the source (RQ-g, TASK-15051) | `CustomaryDayEndpoints.cs:54-58`; CI-W2 |
| | (2a) a known future change cannot be pre-recorded | **Done**: forward dating (TASK-15012) | ledger `SPRINT-150.md:97`; CI-W1 |
| | (2b) history before the current record cannot be corrected | **Open**, carried by QUAL-BF-009 (narrowed at `76f34060`) | `EmployeeHrFactsEndpoints.cs:206-216` |
| | (3) a back-dated save replaces the regime for later agreement periods | **Open**, for stage 2 (the regime's first reader) | `IEmployeeHrFactsReader.cs:22` |
| `:347` S150 settings | (a) the eighteen settings not frozen into a month's proof | **Done** (TASK-15010, TASK-15011, TASK-15013) | `AgreementRuleConfig.cs:65-101` |
| | (b) a manifest from before then reads them as "not set" | **Done, pinned** (TASK-15010-T) | ledger `:92`; CI-W1 `:3713` |
| | (c) a settings-only save lists paid months though nothing reads the settings | **Done**: pay reads them since W2, so the listing is now right | `AgreementRuleConfig.cs:71-75` |

**The result:** two bullets are rewritten (R1, R2) and one is deleted (R3). R3's done-ness is recorded in the sprint log's ledger rows TASK-15010, TASK-15011 and TASK-15013 (`SPRINT-150.md:91`, `:93`, `:95`).

## How the edits were checked

The spec is `roadmap-pass.spec.txt` beside this file. The same script as the register pass (`build-register-pass.js`) checked each old text against `ROADMAP.md` as committed at `76f34060`. Each occurs exactly once, and each is still unique when the three are applied in order. R3's old text runs into the start of the next bullet, so the deletion removes its line break with it.

## Points not settled

- **R1 (b): the 9999-12-31 stop through the API.** The screen never sends 9999-12-31 (`CustomaryDaysEditor.tsx:79-82`), but the API accepts it as a stop. Neither S148 nor S150 ruled whether the API should refuse it. Refusing it would not cure the general case anyway, a started day stopped at any wrong future date, so the bullet keeps that case open whole.
- **R2 (3): whether the regime should be split by agreement period at all.** That is stage 2's design question. The bullet keeps S148's two candidate cures, a per-period history or a warning, without choosing.
- **Two neighbouring bullets were not asked about, and I left them alone:**
  - **`:345`** (the reason-code contract): its trip-wire "if TASK-15051 is cut or has not merged before CI-W2" did not fire. TASK-15051 merged `f97432fd` before CI-W2 (`49367114326`), so that bullet stays deferred as written.
  - **`:348`** ("✅ BUILT IN S146 — part-time staff see their own monthly norm"): a done row the backlog rule would delete; it predates S150.

---

## The edits

### R1. "For S1-9 (the customary-days reader)" — rewritten: one point open, two built in S150

**File:** `ROADMAP.md`

**Why.** Of the bullet's three points, two are built. A wrong future date on a day that has not started can now be undone by a void. The reader's precedence between "every 5 June" and "5 June 2026", and between "all" and "HK", is defined and pinned. The third point is still true in the code at `76f34060`: a day that has already started and was stopped at a wrong future date cannot be corrected. So the bullet keeps only that point, retitled by what it is, since "S1-9" was S150's reader and has shipped, with a dated note naming what S150 built.

**Evidence:**
- `CustomaryDayEndpoints.cs:20-21` (the routes: void "cancel a custom that has not started"), `:266-269` (a second withdraw: 409), `:384-388` (reinstate before the stop: `BEFORE_WITHDRAWAL`), `:441-444` and `:506` (void of a started day: 409), `:41` (the overlap guard).
- `CustomaryDaysEditor.tsx:2-3` (the void "asks first"), `:79-82` (`MAX_DATE` 9999-12-30).
- `CustomaryDay.cs:28-40` (`CustomaryDayPrecedence.Select` and its order).
- The ledger: TASK-15010 (`SPRINT-150.md:91`: "per-day customs and their precedence"), TASK-15011 (`:93`: "the void"), TASK-15014 (`:99`: "HR's editors for both W1 writers"); `CustomaryDayPrecedenceTests` 11 cases (`:1877`); `CustomaryDayVoidTests` 6, added at CI-W1 and green (`:3726`, read-off `:3684-3746`).

```old
- **For S1-9 (the customary-days reader), from S148's 14834 stack (rulings R4 and C2-R3):** customary days are recordable since S148, but **a wrong far-future date cannot be undone in the product.** A row started on a wrong future date can only be stopped the day after it starts, and a row stopped at a wrong future date (up to 9999-12-31) blocks earlier dates for that day and scope through the overlap guard; a row stopped at 9999-12-31 can never be reinstated. S1-9 decides a void (or an editor confirmation on far-future dates). The overlap key is form-exact and leaves out `kind` (ruling 8): "every 5 June" and the single date 2026-06-05 can both be in force, as can scope "all" beside "HK", so the S1-9 reader must define precedence.
```
```new
- **A customary day already in force, stopped at a wrong future date, cannot be corrected in the product (from S148's 14834 stack, ruling R4; narrowed 2026-12-19, S150).** The stop can be set only once (a second withdraw answers 409 "Customary day is already withdrawn"), a void refuses a day that has started (409 "Customary day has already started"), and a reinstatement must start on or after the stop (`BEFORE_WITHDRAWAL`), so a stop at 9999-12-31 can never be reinstated (`CustomaryDayEndpoints.cs:266-269`, `:441-444`, `:384-388`; the screen stops at 9999-12-30, the API accepts 9999-12-31, `CustomaryDaysEditor.tsx:79-82`). Until the wrong date the day stays in force for every covered employee's pay, and the overlap guard refuses another custom for that day and scope (`CustomaryDayEndpoints.cs:41`). S148 named two cures, a void or an editor confirmation on far-future dates; S150 built the void for a day not yet started, not the confirmation and not a corrected stop. *Built in S150:* a custom that has not started can be voided, on the server (TASK-15011, merged `81b979eb`) and in the editor's "Gør ugyldig", which asks first (TASK-15014, merged `e94ebd9a`), CI-verified at CI-W1 (`CustomaryDayVoidTests`); and the precedence the reader needed is defined: an agreement-scoped custom beats an "all" custom, then a single date beats a recurring one (`CustomaryDayPrecedence.Select`, `CustomaryDay.cs:28-40`; TASK-15010, merged `38769815`; `CustomaryDayPrecedenceTests`).
```

### R2. "For S1-9 and the first HR-facts reader" — rewritten: point (3) and point (2)'s history half open, the rest built in S150

**File:** `ROADMAP.md`

**Why.** Point (1) is built: the stage-1 reader chose a refusal at the source over a fallback (RQ-g). Point (2)'s future-dating half is built; its history half is open and already carried by QUAL-BF-009 (narrowed at `76f34060`), so the bullet points there instead of repeating it. Point (3) is open. A save cannot be dated before the open row, and since S150 a save before a scheduled row is refused, so no save overwrites a later row. But the regime is one timeline across agreement periods, so a regime saved within the open row still applies to every later agreement period in it. Its first reader is stage 2 (the regime is read by nothing in S150), so the bullet is retitled for stage 2.

**Evidence:**
- `IEmployeeHrFactsReader.cs:22` ("overtime regime is not read: no calculation uses it yet").
- `EmployeeHrFactsEndpoints.cs:206-216` (never before the open row: `BEFORE_CURRENT_ROW`, or `BEFORE_SCHEDULED_ROW` naming a scheduled row); the QUAL-BF-009 row as narrowed at `76f34060`.
- `CustomaryDayEndpoints.cs:54-58` (RQ-g on create and reinstate; the profile PUT refuses removing a needed window).
- The ledger: TASK-15012 (`SPRINT-150.md:97`), TASK-15051 (`:127`); CI-W1's added classes `HrFactsVoidReplaceTests` 37 and `HrFactsForwardDatingTests` 5 (`:3722`, `:3727`); CI-W2's `CustomaryDayFromTimeValidationTests` 13 (`:7909`).

```old
- **For S1-9 and the first HR-facts reader, from S148's 14834 and 14836 stacks (O-32; rulings 7 and 16 of the wave-6 batches B and C brief adjudication; the HR-facts stack's ruling C2-R2):** (1) a customary day may name a clock time (`FROM_TIME`) for a person with no office hours behind it; the stage-1 reader (S150) defines the fallback. (2) HR facts are dated today or earlier and never before the current record (QUAL-BF-009), so a known future change cannot be pre-recorded and history before the current record cannot be corrected; the first reader adds future dating, with its worklist and lock. (3) A back-dated HR-facts save supersedes everything after its date, so for a person whose agreement changed back and forth, a save dated in an earlier period can overwrite a later period's regime; the first reader needs a per-period history or a warning on a back-dated save.
```
```new
- **For stage 2, the overtime regime's first reader (from S148's 14836 stack: rulings 7 and 16 of the wave-6 batches B and C brief adjudication; the HR-facts stack's ruling C2-R2; narrowed 2026-12-19, S150):** a back-dated HR-facts save replaces the person's open row from its date. So for a person whose agreement changed back and forth, a regime saved for an earlier agreement period also replaces the regime of the later ones; the regime's first reader needs a per-period history or a warning on a back-dated save. No calculation reads the regime yet (`IEmployeeHrFactsReader.cs:22`). The history half of the dating rule also stays open: nothing can be dated before the person's current record (QUAL-BF-009, narrowed at S150's close; since S150 a wrong membership row there reaches pay). *Built in S150:* (1) a clock-time (`FROM_TIME`) customary day is refused unless every local profile in its scope has an office-hours window on every weekday it can fall on, and the profile save cannot remove a window such a day needs (RQ-g; `CustomaryDayEndpoints.cs:54-58`; TASK-15051, merged `f97432fd`; `CustomaryDayFromTimeValidationTests`, green at CI-W2); (2) HR facts can be dated ahead, with HR's worklist and the pay-inputs lock, and a row not yet started can be voided or replaced (TASK-15012, merged `e94ebd9a`; `HrFactsForwardDatingTests`, `HrFactsVoidReplaceTests`, green at CI-W1).
```

### R3. "For S150 (stage 1 …)" — deleted: every point done in S150

**File:** `ROADMAP.md`

**Why.** The backlog's rule is "delete the row when done" (`ROADMAP.md:145-146`), and all three points are done.
- **Frozen into the proof:** the eighteen settings are `AgreementRuleConfig` members (nine members for the eighteen columns), laid over by the local profile and frozen into each month's proof (W1).
- **"Not set" before then:** a manifest written before W1 reads them as "not set", as the row said it would, and this is pinned.
- **The worklist note is no longer an oddity:** a settings-only save listing paid months is now correct, because since W2 pay reads the settings (the caps and the above-cap action when it settles flex; office hours and the credit basis for a day's planned hours).

**Where the done-ness is recorded:** the sprint log's ledger rows TASK-15010, TASK-15011 and TASK-15013 (`SPRINT-150.md:91`, `:93`, `:95`) and the plan's W1 (O-5: ADR-017, the overlay). The old span runs into the start of the next bullet so the deletion takes its line break with it.

**Evidence:**
- `AgreementRuleConfig.cs:65-75` (the eighteen columns as nine nullable members; "NULL = not set"; "The Rule Engine reads OfficeHours and PaidAbsenceCreditBasis for pay … It reads the seven flex settings when it settles flex"), `:77-101` (the members).
- `ConfigResolutionService.cs:265` (`ApplyProfileOverlay`).
- The ledger: TASK-15010 (`SPRINT-150.md:91`), TASK-15010-T (`:92`: "pre-W1 manifests read from real stored bytes"), TASK-15011 (`:93`: "the local profile's eighteen flex settings in the overlay"), TASK-15013 (`:95`); `W0ManifestReplayTests.Replay_OfAManifestStoredBeforeWaveOne_Succeeds_ByteIdentical` green at CI-W1 (`:3713`).
- TASK-15042 (`SPRINT-150.md:119`: "the profile-settings note now says pay reads them").

```old
- **For S150 (stage 1; S149 before the ruling of 2026-11-27), from S148's wave-6 batch-A adjudication, ruling 9:** the local profile's eighteen new settings (flex periods, caps and actions, office hours, the paid-absence credit basis) are saved, validated and audited since S148 but are **not yet frozen into a month's proof**: `AgreementRuleConfig` has no member for them. They are frozen with their first reader in S150, as R-21 rules for the HR facts. A manifest written before then reads them as "not set". Also for S150: a settings-only save puts paid months on HR's correction worklist although nothing reads the settings in S148 (the 14832 stack's Fable N5; told to the owner at O-17).
- **✅ BUILT IN S146 — part-time staff
```
```new
- **✅ BUILT IN S146 — part-time staff
```

---

## Revision history

| Draft | Date | By | What changed |
|---|---|---|---|
| 1 | 2026-12-19 | `planner` (Opus 5.5) | First draft, against master `76f34060`: 3 edits; every old span checked by script (unique at the commit, unique in order, cell counts kept) |
