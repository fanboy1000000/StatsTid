# PLAN: Sprint 156, the leader sees blank days, admin screens tell the truth, vacation is counted by the day

*Draft 2, 2026-12-24, by the `planner` (Opus 5.6). It carries out `.claude/plans/s156/refinement/REFINEMENT-s156-r3.md` ("REF") with the rulings in `.claude/plans/s156/rulings/`. Rulings win over REF. A-, B- and C-numbers are REF's criteria. Nothing was built or run for this plan.*

| | |
|---|---|
| **Status** | Draft 2, for Step 0b cycle 2 |
| **Base commit** | `5b59dbe8`, S155's close. Also the Step 7a base. Work continues from `0f6427c1` on `s156-w0` (no code differs between the two) |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings on Fable 5.2, the floor. `rule-engine` and `backend-infrastructure` on Opus; `ux`, `test-qa`, `constraint-validator` on Sonnet. External lens: Codex |
| **Owner's answer awaited** | Question 1, the month that is not over. Only 15610 and rows C-4, C-9a, C-12 wait |
| **Size** | 12 code tasks, 10 test tasks. No new table, column or route. One new event |
| **CI** | CI-1, CI-2, CI-3 on K, the close push |

## Plain-language summary

After S156 a leader sees that a month was sent with blank days, and which ones. HR's follow-up page no longer shows 0 when a number could not be read. The person drawer never mixes two people, never saves something HR did not change, and says exactly what was stored when a save goes half wrong. The local agreement page opens on the agreement in force and no longer reaches back in time by itself. Vacation in part months is counted by the day, as the law says.

**The order.** Part C starts with a step that changes no number: the calculation gets its new form, and every caller passes the leaving date. After that the new tests can be compiled and shown red. The server tasks and most pages do not touch each other's files, so they run at the same time.

## Rules for the build

1. Each task in its own worktree from `s156-w0`. **The brief names the sha. It must hold the merges under "Must hold" in the ledger, and the agent checks that first.** At most six agents at a time. Builds share one lock.
2. No two tasks that run at the same time own the same file.
3. **Tests first.** A `-T` task is written from REF and "Contracts" by an agent that has not seen the code change. The implementer continues on that branch, and the pair merges as one.
4. An implementer never changes an expected value, only constructors and test-host wiring.
5. A code task may start when its `-T` is committed. It merges after CI-1 is read; page-only pairs may merge when their red run is recorded locally.
6. A contract changes only by ruling.

## Contracts

JSON is camelCase. **R/** = `tests/StatsTid.Tests.Regression/`, **U/** = `tests/StatsTid.Tests.Unit/`, **E/** = `src/Backend/StatsTid.Backend.Api/Endpoints/`, **I/** = `src/Infrastructure/StatsTid.Infrastructure/`, **SK/** = `src/SharedKernel/StatsTid.SharedKernel/`, **F/** = `frontend/src/`, **AP/** = `F/pages/admin/`.

### K1. Blank days (15601)

- `TeamOverviewEmployeeRow.blankWeekdays`: `string[] | null`, dates `yyyy-MM-dd`, ascending. Null when `submittedToManager` is false (`E/ApprovalEndpoints.cs:1549`), else the stored list, which may be empty.
- The list, column "Advarsler": a chip "4 tomme dage" or "1 tom dag", after "Manglende fordeling" when both apply. "—" only when neither does.
- The opened month, first line of `ManagerSkemaView`: "Tomme dage: 3., 4., 5. og 6. marts". One day: "Tom dag: 3. marts". None: no line.

### K2. Vacation by the day (15602, 15609, 15603, 15610)

```csharp
public static decimal EarnedToDate(
    string entitlementType, decimal annualQuota, DateOnly accrualYearStart,
    DateOnly? employmentStart, DateOnly asOf, DateOnly? employmentEnd)
```

- **15602 changes only the form.** Same numbers and the same order of dates as today, and the leaving date must now be written (it may be null). The part-time parameter and `AccrualCalculator` with its tests are gone. `VacationSettlementService.cs:1911`, `:1913` and `SkemaEndpoints.cs:2062` pass null, as they in effect do today.
- **15609 changes the rule**, as REF C1 and C2:
  - `VACATION`: 2.08 for a whole month, else 0.07 × days, at most 2.08. Every other type: 0.42 × days ÷ days in the month. Both × quota ÷ 25 or ÷ 5. Multiply before dividing.
  - Never above the quota. Twelve whole months are exactly the quota. Only the twelve months from `accrualYearStart` count. Last step: `Math.Round(x, 2, MidpointRounding.ToEven)`.
  - `accrualYearStart` 1 January 2025, hired 1 July 2025, read on 31 May 2026, særlige: 2.52.
  - The two settlement calls pass the leaving date. `SkemaEndpoints.cs:2062` keeps null, with the reason in a comment. Termination snapshots store `S26_PART_MONTH_BY_DAY`; year-end snapshots store no name.
- **The month that is not over** is one private function in `AccrualMath`. 15609 leaves it as today: a month under way counts to its end, or to the last employed day if that is known. 15610 changes only that function.
- **Labels,** all in 15603: "ved månedens udgang" on the Ferie card, the særlige card and the yearly table. The tile: "Optjent med denne måned minus al registreret ferie", which is true of today's rule.

| The owner's answer | 15610 is |
|---|---|
| A, nothing until the month is over | 0 for a month whose last employed day has not come. C-4, C-9a and C-12 as in REF. The tile: "Optjent til i dag minus al registreret ferie" |
| B, by the day | The days up to today × the day rate. New numbers for the three rows. The tile as under A |
| C, the whole month at once | Not needed. The three rows are rewritten to the numbers of today's rule |

### K3. The server's checks (15604, 15611, 15612)

| Rule | Answer |
|---|---|
| **Agreement code** on create, change of person, and the agreement-code route: no published configuration in force on the *checked date*, with that date's OK version | 400 `{ error: "agreement_code_not_in_force", message }`: "Overenskomsten HKK findes ikke eller gælder ikke den 24-12-2026." |
| The checked date | The later of the change's first day and today (Danish). On creation: today. No code sent: no check |
| Place | Last before the transaction, see the next table. One's own record with a made-up code: 400 |
| **OK version** on creation not known to `OkVersionResolver` (new `IsKnown(string)`) | 400 `{ error: "ok_version_unknown", message }`: "OK-versionen OK99 findes ikke." |
| **E-mail** on change of person | Missing or null: unchanged, as today. Empty or only spaces: **cleared**, stored as null. Else trimmed |
| **Hidden absence type** not in `AbsenceTypeLabels` | 400 `{ error: "absence_type_unknown", message }`: "Fraværstypen CAREDAY findes ikke." After the 403 |
| A change that changes something | The row, event `AbsenceTypeVisibilityChanged { orgId, absenceType, isHidden }` on stream `org-{orgId}`, and one audit row for that organisation, in one transaction |
| Nothing changed (also "show" for a type never hidden) | 200, nothing written. Judged by the write statement itself, so two at once give one event |
| **Payroll code**, POST, PUT and gap-fill: blank `timeType`, `agreementCode` or `okVersion` | 422 `{ error: "mapping_key_missing", message }`: "Angiv tidstype, overenskomst og OK-version. Felterne må ikke være tomme." Beside today's check for a blank pay code: after the 422 for dates, before the 428. A field left out of the body is still refused by the framework |
| **Unit moved** to where its name exists | 409 with the text create gives today (`E/UnitEndpoints.cs:268`) |
| **Unit deleted**, a child clashes one level up | 409 `{ error, unitName, message }`: "Enheden kan ikke slettes. Under den ligger Drift, og der findes allerede en enhed med det navn et niveau op. Omdøb den ene først." The first child by name if there are several. Only `idx_units_active_name` counts |

**The order of refusals** in the three routes. The agreement check decides nothing that the transaction decides.

| Route (`E/AdminEndpoints.cs`) | Before it, as today | After it, inside the transaction |
|---|---|---|
| Creation, POST | 403 access; 400 organisation; **409 number or user name known**. Then the OK version, then the agreement | Everything else |
| Change of person, PUT | 404; 428; 403 access; for a transfer 403 and 400 on the new organisation; 403 departed self; 422 no date | 412; 409 moved meanwhile; for a transfer 403 self, 400 date, 422 reports, 422 unit; the writer's 422; 403 own agreement |
| Agreement code, PUT | 404; 403 access, departed self included; 400 empty code; 422 no date; 428 | 404; 412; 409 moved meanwhile; the writer's 422 and 409; 403 own agreement |

**The constraints read** (`GET /api/config/constraints`): each row gets `inForceToday` (bool: `OkVersionResolver.ResolveVersion(CopenhagenBusinessDate.Today(timeProvider))` equals the row's version) and `normModel`, `annualNormHours`, `eveningStart`, `eveningEnd`, `nightStart`, `nightEnd`, `eveningRate`, `nightRate`, `weekendSaturdayRate`, `weekendSundayRate`, `holidayRate`, typed as in the agreement list. 23 members. Access is unchanged.

### K4. A failed read (15600) and the follow-up page (15605)

`<ReadFailed what="Medarbejdere" onRetry={fn} busy={bool} />` in `F/components/ui`: an `Alert` with role `alert`, "Medarbejdere kunne ikke hentes." and the button "Prøv igen", off while `busy`.

| Tile | Shows |
|---|---|
| First read under way | "Henter…" |
| Read again | The number it had. The payroll tile: "Henter…" |
| Last read failed | "Kunne ikke hentes", no number, no second count |

Above the tiles, when any failed: "2 af 11 kunne ikke hentes." and "Prøv igen", which reads only those. A full list that failed is read again when it is reopened.

**Roles page.** Scope "Global": the organisation field is hidden and `orgId` is not sent. Failed reads: `ReadFailed` with "Organisationer" and "Brugere", and no "Ingen brugere fundet".

### K5. The position page (15606)

As the payroll codes page: the row is kept as opened, and its version is sent. If the list now holds a newer version, the row shows "Gemt nu: {værdi}" beside each typed field, "Tilpasningen er ændret, siden du åbnede den. Vælg, hvad der skal gælde.", "Gem mine i stedet" and "Behold det gemte". "Gem" is not shown then. An open switch closes with "Tilpasningen er ændret imens. Prøv igen.". A 412 keeps the typed values and gives today's banner.

### K6. The person drawer (15608)

**What is sent.** A request goes out only when a field in it changed, and it carries only those fields. "Changed" compares the value to be sent with the one the field was filled with: at the opening, or by a planned change when the date falls inside it.

| | Request, in this order | Fields | Also carried |
|---|---|---|---|
| 1 | `PUT /users/{id}` | Name, e-mail, organisation, agreement; on a transfer also the unit | The date, with organisation or agreement. The planned-change choice, with agreement |
| 2 | `PUT /employee-profiles/{id}` | Part-time, position; **always both values** | The date, the planned-change choice |
| 3 | `PUT …/birth-date` | Birth date | |
| 4 | `PUT …/employment-start-date` | Hire date | |
| 5 | `PUT …/entitlement-eligibility/CHILD_SICK` | Child's sick day | Its own version |
| 6 | `PUT /users/{id}/unit` | Unit, when the organisation is the same | |
| 7 | `POST` or `DELETE …/leaders` | Leader added or removed (removed only when unit and organisation are unchanged) | |

Requests 2 to 5 are HR's. Requests 1 to 4 and 6 each send the version the one before returned. **Creation:** `POST /users`, then 6, then 7.

| Field | Compared as |
|---|---|
| Name, e-mail, position | Trimmed; empty is none. A cleared e-mail is sent as `""` |
| Part-time | Number. Not readable: "Deltid skal være et tal." and nothing is sent |
| Child's sick day | The switch's value, not whether it was touched |
| Agreement, organisation, unit, dates | The value |

- The server demands both values in request 2 (QUAL-366). When the date is earlier than today and one of them is changed, a line at the date says: "Deltid og stilling gemmes sammen og gælder begge fra den valgte dato."
- **Date earlier than today:** two ticks appear at the date, "Lad også overenskomsten gælde fra datoen" and "Lad også deltid og stilling gælde fra datoen", each only when that value is unchanged. Off by default. Ticked, the value counts as changed. These replace B-9c.
- **A planned change:** the tick "også den planlagte ændring" is offered as today: the value is changed, and the date lies before the planned one. When it is no longer offered, it is cleared. Alone it sends nothing. When something is planned, the choice is sent as true or false with its request, for request 1 only when the agreement code is in it.
- **The date alone,** no tick and nothing changed: nothing is sent. "Vælg også, hvad der skal gælde fra datoen."
- Nothing changed at all: nothing is sent. "Der er ingen ændringer at gemme."
- A field that was not read is never sent, whatever its value says.

**What comes back.** `saveEdit` and `savePlacement` both return `verdict` and `steps`:

```ts
type StepOutcome = 'stored' | 'refused' | 'uncertain' | 'notTried'
interface SaveStep { field: SaveField; outcome: StepOutcome; typed?: string; reason?: string }
type SaveField = 'created' | 'displayName' | 'email' | 'organisation' | 'agreement' | 'partTime'
  | 'position' | 'birthDate' | 'hireDate' | 'childSick' | 'unit' | 'leaderAdded' | 'leaderRemoved'
type Verdict = 'stored' | 'nothing' | 'partial' | 'conflict' | 'uncertain'
```

- **Requests have outcomes, not fields.** `steps` holds the changed fields, in the order of the table. All changed fields of one request share its outcome. Only the fields of *later* requests are `notTried`. An unchanged field is never named: neither the name in a transfer, nor the part-time value sent along with a position.
- The save stops at the first request that is not stored.
- `conflict`: 412 on any request, and 409 on requests 1 to 6. One exception: 409 on the hire date with `recordedEmploymentEndDate` in the body is a refusal (`E/EmploymentDateEndpoints.cs:277-289`). `uncertain`: status 0, or 500 and above. All else is a refusal: `nothing` when no request was stored, else `partial`.
- `reason`, requests 1 to 5: today's Danish sentences for a transfer's date, else the answer's `message`, else its `error`, never raw JSON. **Requests 6 and 7: the fixed Danish sentence `useUnitMutations.ts` gives for the status.** That file is 15605's. Request 7, DELETE, 404: "Medarbejderen er ikke længere leder af enheden." (15605 adds it). Under `conflict` the refused request carries no reason of its own: the heading has said it.
- When one reason covers several fields it is said once: "Ikke gemt: navn og e-mail – {årsag}."

| Verdict | Drawer | Text |
|---|---|---|
| `stored` | Closes | As today |
| `nothing` | Open, everything typed stays | The reason |
| `partial` | Locked | "Gemt: navn og enhed. Ikke gemt: deltid 0,8 – {årsag}; leder af Drift – ikke forsøgt." |
| `conflict` | Locked | "Medarbejderen er ændret af en anden." then the lists above, if anything |
| `uncertain` | Locked | "Det er uvist, om {felt} blev gemt." then the lists above, if anything |
| `uncertain` on "Opret" | **Not locked,** everything typed stays | "Det er uvist, om medarbejderen blev oprettet. Prøv igen: findes medarbejderen allerede, får du det at vide." |
| 409 on "Opret" | Open | "Der findes allerede en medarbejder med dette nummer eller brugernavn." |
| Created, unit or leader **refused** (4xx) | Locked | "Medarbejderen er oprettet, men ikke placeret i {enhed}: {årsag}" or "Medarbejderen er oprettet og placeret i {enhed}, men ikke gjort til leder: {årsag}". For 409 and 412 on the *unit* the reason is "medarbejderen er ændret af en anden."; the leader step always has its fixed sentence |
| Created, unit or leader **uncertain** | Locked | "Medarbejderen er oprettet. Det er uvist, om medarbejderen blev placeret i {enhed}." or "Medarbejderen er oprettet og placeret i {enhed}. Det er uvist, om medarbejderen blev gjort til leder." |
| In both, leader wanted but not reached | | Then: "Leder af {enhed} – ikke forsøgt." |

- **Locked** = fields, "Gem" and "Opret" are off. "Luk" and **"Hent medarbejderen igen"** work.
- **"Hent medarbejderen igen":** the lists of the old and the new organisation are read, the person's *new* row is found, then the ordinary opening, in the new organisation if the person moved (the search's way, `OrganisationOgMedarbejdere.tsx:129-135`). The "Ikke gemt" text stays above the drawer until the next save or close.
- The list cannot be read: still locked, "Medarbejderlisten kunne ikke hentes. Prøv igen." The person is in no list: the drawer closes with "{Navn} findes ikke længere i en liste, du kan se.", and the "Ikke gemt" text with it.

**One number per opening (rulings 25, 32)** covers the reads, "Gem", removal, the approver's section, and creating a missing profile (`onProfileCreated`, `onPendingChange`). A late answer changes nothing in a newer drawer. The lists of both organisations are still read again, and a toast says "{Navn}: " and the same text as above.

**A field that was not read** is locked with "Kunne ikke hentes" and "Prøv igen", which reads that field alone. The child's sick day takes its own version from that read. The person's version never moves by a read.

**The agreement menu** always holds the person's own code.

### K7. The local agreement page (15607)

- Agreements and versions come from the constraints read; it opens on the row with `inForceToday`. The central values come from the same row. Failed: `ReadFailed` with "Centrale overenskomster". A version not in force: "OK24 gælder ikke i dag. Ændringer virker kun for dage, hvor OK24 gjaldt."
- **`ProfileEditor`'s inputs:** `centralConfig: ConfigConstraint | null` (the generated type), `today: string` and `versionInForce: boolean`. The editor calls no hook for them. The page reads today with `useCalendarToday()`.
- "Gælder fra" starts as today, for a version not in force as empty. "Gem" is on when a value is changed; for a first profile, when a value and a date are set.

| Date | Line under it |
|---|---|
| Earlier than today | "Ændringen gælder fra 1. maj 2026, også for måneder der allerede er godkendt eller sendt til løn." |
| The profile's own start | The same, then "Den nuværende periode rettes; der startes ikke en ny." |

- The conflict banner gets the button "Genindlæs". A value switched on but blank: "Udfyld værdien, eller slå den fra." and nothing is sent.

## Task ledger

| Task, role | What, and files it owns | Criteria | Must hold (besides its own `-T`) | Size |
|---|---|---|---|---|
| **15600** `ux` | K4, `ReadFailed` alone, with its test. `F/components/ui/ReadFailed.tsx`, `.module.css`, `index.ts` | – | – | XS |
| **15601** `backend-infrastructure`, then `ux` | K1. `E/ApprovalEndpoints.cs`; `Contracts/ApprovalResponses.cs`. Then `F/pages/approval/TeamOversigt.tsx`, `ManagerSkemaGrid.tsx`, with `.module.css` | A-1 to A-4 | The page half: its server half and the types commit | S |
| **15602** `rule-engine` | K2, the form. `SK/Calendar/AccrualMath.cs`; `AccrualCalculator.cs` deleted; `ValidateEntitlementRequest.cs` (comment); the ten calls in `E/BalanceEndpoints.cs`, `E/SkemaEndpoints.cs`, `I/VacationSettlementService.cs`; the calls in tests, and the test changes listed below. Other scopes: allowed by ruling 41 | GUARD: every number unchanged | – | S |
| **15609** `rule-engine`, then `backend-infrastructure` | K2, the rule, and the comments with the old formula (REF C3). Same source files; `VacationSettlementSnapshot.cs`, `DefaultEntitlementConfigs.cs`, `init.sql` (comments only). Runs the DemoSeed tests; if the demo data books more than the new limit, `DemoGenerator.cs:689-701` changes, not the rule | C-1 to C-3, C-5 to C-10, without C-9a | 15602 | M |
| **15610** `rule-engine`, then `ux` | **Waits for Question 1.** The one function in `AccrualMath.cs`; `F/pages/ArsoversigtPage.tsx` | C-4, C-9a, C-12, the tile's new label | 15609, 15603 | S |
| **15603** `ux` | The three labels. `F/components/BalanceSummary.tsx`, `F/pages/ArsoversigtPage.tsx`. Writes its own tests | C-11, with the tile's sentence from K2 | – | XS |
| **15604** `backend-infrastructure` | K3, agreement code, OK version, e-mail. `E/AdminEndpoints.cs`; `SK/Calendar/OkVersionResolver.cs` | B-19 to B-20, rulings 37, 42 | – | S |
| **15611** `backend-infrastructure` | K3, constraints and hidden types. `E/ConfigEndpoints.cs`; `Contracts/ConfigResponses.cs`; `I/AbsenceTypeVisibilityRepository.cs`; new event, mapper; `EventSerializer.cs`; `Program.cs` | B-14 (server), B-21 | – | S |
| **15612** `backend-infrastructure` | K3, units and payroll codes. `E/UnitEndpoints.cs`; `E/WageTypeMappingEndpoints.cs` | B-22, B-22a, B-23 | – | S |
| **15605** `ux` | K4. `AP/opfoelgning/OpfoelgningPage.tsx`, `.module.css`; `AP/RoleManagement.tsx`; `F/hooks/useUnitMutations.ts` (deleting a unit shows the server's `message` on 409; the 404 sentence for removing a leader) | B-1 to B-5 | 15600 | S |
| **15606** `ux` | K5. `AP/PositionOverrideManagement.tsx`, `.module.css` | B-6, B-7 | – | S |
| **15607** `ux` | K7. `F/pages/config/ConfigManagement.tsx`; `F/components/config/ProfileEditor.tsx`; `F/hooks/useConfig.ts` | B-14 to B-18 | 15600, 15611, the types commit | M |
| **15608** `ux` | K6. `AP/enhedsspor/PersonDrawer.tsx`, `StrukturPanel.tsx`; `AP/OrganisationOgMedarbejdere.tsx`; `AP/editPerson/` (all but its tests); `F/hooks/useEditPerson.ts`, `usePlacement.ts`, `useAdmin.ts`, `useRoster.ts` | B-8 to B-13, rulings 31 to 39, 43 to 46 | 15600 | L |
| **15613 to 15616** | Reserved for what the reviews find | | | |

**15608 is built in this order,** each part committed alone: what is sent and what comes back (the hooks), the opening's number, unread fields, the texts and the lock, opening again.

**What 15602 may change in tests.** Everywhere else only the call, and no expected number.

- `AccrualCalculatorTests` is deleted. `AccrualMathTests` has a counterpart to each of its cases except the forwarding one, so none moves.
- In `AccrualMathTests` three are deleted: `EarnedToDate_PartTime_ScalesLinearly_ExactFractional`, `EarnedToDate_MidFerieaarHire_PartTime_AccrualStartIsMaxOfDates_ThenScaled`, `EarnedToDate_NullEmploymentEnd_EqualsFiveArgCall_ByteIdentical`.
- In `AccrualMathSingleSourceTests` the row for `AccrualCalculator.cs` (`:111`) goes.

### Tests first

`test-qa` for server tests, `ux` for page tests. 15600 and 15603 write their own. A `-T` starts from the W0 sha, except 15609-T1 and T2 (from the merge of 15602) and 15610-T (from the merges of 15609 and 15603). Its branch is the first thing its code task merges.

| Task | New | Existing tests it changes |
|---|---|---|
| **15601-T** (server and page) | Cases in `TeamOverviewAggregateTests`, `RejectedMonthVisibilityTests`, `TeamOversigt.test.tsx`, `TeamOversigt.bulkApprove.test.tsx`, `ManagerSkemaGrid.test.tsx`, `FollowUpLists.test.tsx` | `blankWeekdays` in the row builders of `TeamOversigt.test.tsx`, `.version`, `.bulkApprove`, `TeamRowDetail.test.tsx` and `approvalTypedWire.test.ts`; the field count in `S116ApprovalSpecRuntimeTests` |
| **15609-T1**, unit and settlement | `U/AccrualMathTests` rewritten to the new numbers; the guard's new fingerprints; `R/Settlement/` rows C-7 to C-7e | `EntitlementPeriodResolverTests`, `TerminationSettlementTests`, `SpecialHolidayLeaverAccrualCapTests`, `SettlementReversalTests`, `SettlementAnchorCaptureTests` |
| **15609-T2**, figures and booking | C-5, C-8, C-9 in `YearOverviewTests`, `BalanceSeriesTests`, `SkemaAccrualCapTests`; C-9a on the month's last day (31 March: 1.01), which holds under every answer | Those three, `LeaverAccrualEndCapTests`, `S120BalanceSpecRuntimeTests`; to be read: `RevaluationBalanceSeedTests`, `YearOverviewSettlementClockParityTests` |
| **15610-T** | C-4, C-9a's day before the month's end, C-12, the tile's new label. *After the answer* | Rows that read during a month |
| **15604-T** | Cases in `AdminEndpointsAgreementCodeTests`, one's own record included; an e-mail case beside them; `OkVersionResolverTests` (GATE) | Made-up codes in *test data*, if a create or change goes through the API |
| **15611-T** | `R/Config/AbsenceTypeVisibilityTests`; clock cases in `S119ConfigSpecRuntimeTests` | Its member count (11 to 23); `EventSerializerCoverageTests`, `G1EventSerializerGoldenTests` (GATE); `projectsConfigTypedWire.test.ts` |
| **15612-T** | Cases in `S104UnitManagementTests`, `WageTypeMappingBlankCodeTests` | – |
| **15605-T, 15606-T** | Cases in `OpfoelgningPage.test.tsx`, `PositionOverrideManagement.test.tsx`; new `RoleManagement.test.tsx`; B-4a in `RoleAssignmentGrantRevokeEndpointTests` (15612-T writes that one) | None. 15606-T runs the other files that show the position page: `configEditors.fu1` to `.fu4`, `.labelRemoved`, `.nearestMondayOffer`, `PositionOverrideManagement.localAdminReadOnly` |
| **15607-T** | New `ConfigManagement.versionInForce.test.tsx`; cases in `ProfileEditor.test.tsx` | The inputs in `ProfileEditor.test.tsx`, `.d6Fields` (also the start date, `:118`), `.d6FieldNotes`, `.officeHoursWarning`, `.overtimeFieldNotes`, `configEditors.labelRemoved.test.tsx`; the provider and the read in `ConfigManagement.profileHistory.test.tsx` |
| **15608-T** | One fake server that checks versions, `AP/enhedsspor/__tests__/personServer.ts`. Cases in `useEditPerson.test.tsx`, `usePlacement.test.tsx`, `StrukturPanel.test.tsx`, `PersonDrawer.test.tsx`; new `PersonDrawer.halfSaved.test.tsx`, `PersonDrawer.backdated.test.tsx` | `useEditPerson.test.tsx:183-400` (the first request is no longer always sent); `usePlacement.test.tsx` (the new answer); `PersonDrawer.createProfile`; `PersonDrawer.effectiveDate.test.tsx:299`, `:549`, `:594`, which expect requests with nothing changed in them. The choice's assertions in `PersonDrawer.scheduledChange.test.tsx:241-300` stay |

**Rows the rulings add to 15608-T**

| Ruling | Row |
|---|---|
| 32 | Anna's missing profile is being created, she is closed, and Bo is opened and typed in. Anna's answer changes neither Bo's fields nor his version, and Bo's "Gem" is not held back |
| 33 | "Opret" gets no answer: open, typed values kept, the sentence. Again: 409 and its sentence |
| 34 | A switch turned on and off, spaces after the name, "1" for "1,000": nothing is sent. Opened at 23:59 and saved at 00:01: the date is not a change. "abc" in part-time: refused, nothing sent |
| 35 | After "Hent medarbejderen igen" the "Ikke gemt" text is still there; gone after the next save. When the drawer must close, the toast holds it |
| 36 | A held transfer, stored; part-time refused after Bo was opened. The toast names stored, refused and not tried, and both lists are read |
| 37 | A cleared e-mail is sent as `""`, and the next opening shows it empty. Server: 15604-T |
| 38, 39 | HK until 30 November, AC since. Date 1 November, only the birth date or name changed: no agreement code in the request. Tick on: AC is sent. Date alone: nothing sent. **B-9c is replaced by these** |
| 43 | Name, e-mail and agreement changed, request 1 refused with 422: all three "ikke gemt" with one reason, the birth date "ikke forsøgt". The same with status 500: all three "uvist". A transfer without a new name does not name the name |
| 44 | Created, then the unit answers 500: "uvist", leader "ikke forsøgt". Created and placed, then leader answers 500: "uvist" |
| 45 | Agreement changed, tick on, agreement changed back: nothing is sent. Changed again: the tick is off. The same when the date moves into the planned period |
| 46, 55, 57 | Leader refused with 422, and with 409 after creation: the hook's sentence, not the server's. Removing a leader who is gone (404): the new sentence; one row at the hook too (15605-T) |

**Server test for ruling 38** (15604-T, GUARD): a change of name dated 1 November without a code leaves the November row as HK; with AC it becomes AC.

### Shared files

| File | Tasks, in order |
|---|---|
| `AccrualMath.cs` and its callers | 15602, 15609, 15610 |
| `ArsoversigtPage.tsx` and its test | 15603, 15610 |
| `YearOverviewTests`, `SkemaAccrualCapTests`, `AccrualMathTests` | 15609-T1/T2, 15610-T |
| `FollowUpLists.test.tsx` | 15601-T only. 15605 does not touch the lists |
| `openapi.json`, `api-types.ts` ("the types commit"); registers, ADR notes, `FRONTEND.md`, the audit catalogue | The Orchestrator |

## Waves

| Wave | Side by side | Ends with |
|---|---|---|
| **W0** | 15602. 15600. 15604-T, 15611-T, 15612-T, 15601-T | 15602 and 15600 merged; 15602 after a green local unit suite and the settlement classes |
| **W1** | 15609-T1, 15609-T2. 15605-T, 15606-T, 15608-T, 15607-T. 15603 as a place comes free | **CI-1** |
| **W2** | 15604, 15611, 15612, 15601 (server) and 15609. 15605, 15606 and 15608 as places come free | Merged after CI-1 is read. Then **the types commit**: both API files regenerated for 15601 and 15611, together with the page fixtures typed by them |
| **W3** | 15601 (page), 15607, 15608's last parts | **CI-2** |
| **Any time after 15609** | 15610-T, 15610 | Before K |

- 15608 is the longest chain. Its `-T` starts first in W1, and it needs only 15600: it is built against the contracts, not the server tasks.
- **Page fixtures typed by `api-types.ts`** (`projectsConfigTypedWire`, `approvalTypedWire`, the `TeamOversigt` and `TeamRowDetail` builders) are a commit of their own on their `-T` branch, taken up by the types commit. Their recorded red is vitest's, not tsc's.
- W2's server tasks may start in W1, as soon as their own `-T` is committed. They only *merge* after CI-1.
- **No answer to Question 1 when W3 is done:** ask again. If it must wait, 15610 moves to the next sprint. The running month stays as today, and the tile already says so.

**What is cut first:** the roles page (B-4, B-5), then "Genindlæs" on the local page (ruling 24). After that 15606. Parts A and C and 15608 are not cut.

## What must be red

Branch `ci/s156-w0`: from `s156-w0`, merged in this order: 15602, 15604-T, 15611-T (server), 15612-T, 15601-T (server), 15609-T1, 15609-T2. Page tests are shown red locally, with `VITEST_FS_MODULE_CACHE=false`. Trait `[Trait("S156","RED"|"GUARD"|"GATE")]`: GATE needs a type or method the sprint creates and cannot compile without it, so it lives on the code branch, not here: `EventSerializerCoverageTests`, `G1EventSerializerGoldenTests` (15611) and the `IsKnown` cases in `OkVersionResolverTests` (15604). The `-T` agent writes them there once the implementer has committed the bare type. **Any other red test, or another text, stops the merges until it is explained.**

| Criterion | Class | Expected failure on CI-1 |
|---|---|---|
| A-1, A-2 | `TeamOverviewAggregateTests`, `RejectedMonthVisibilityTests`, `S116ApprovalSpecRuntimeTests` | `blankWeekdays` missing |
| B-14, server | `S119ConfigSpecRuntimeTests` | `inForceToday` missing |
| B-19 | `AdminEndpointsAgreementCodeTests` | Expected 400, actual 200 or 201, three routes |
| B-19a, B-19b | Same | Expected 400, actual 200; expected 400, actual 201 |
| B-19c, the code that takes effect later | Same | Expected 400, actual 200 |
| Ruling 42, own record | Same | Expected 400, actual 403, both PUT routes |
| Ruling 37 | Same | Expected null, actual an empty text |
| B-21 | `AbsenceTypeVisibilityTests` | Expected 400, actual 200; expected one event, actual none |
| B-22 | `S104UnitManagementTests` | Expected 409, actual 500, move and delete |
| B-23 | `WageTypeMappingBlankCodeTests` | Expected 422, actual 201 on POST and gap-fill, 404 on PUT |
| C-1 | `AccrualMathTests` | Expected 2.22, actual 6.25; expected 0.45, actual 1.25 |
| C-5, the method's own row | Same | Expected 2.52, actual 4.58 |
| C-2, C-3, C-6 | Same | Expected REF's number, actual quota × months ÷ 12 |
| C-5 | `YearOverviewTests`, `BalanceSeriesTests`, `SkemaAccrualCapTests` | December 2025: expected 0, actual 2.5. May 2026: expected 2.52, actual 4.58. Booking: expected a refusal, actual 200 |
| C-7, C-7a, C-7b | `TerminationSettlementTests` | Expected 13.53, actual 14.58; expected a debt of 2.78, actual 1.25 to pay out |
| C-7e | Same | Expected 13.53, actual 25 |
| C-8 | `BalanceSeriesTests` | Expected the hand-computed figure |
| C-10 | `AccrualMathSingleSourceTests` | The new rates are not in `AccrualMath` |

- **GUARD:** A-4's second part, B-4a, B-7, B-19's five real codes, B-19c's acceptance, B-20, B-21's 403, B-22a, ruling 38's server test, C-7c, C-7d, C-9, every test for 15602.
- **RED on the page:** A-1, A-3, B-1 to B-6, B-8 to B-13, B-15 to B-18, C-11, rulings 32 to 39 and 43 to 46. **GUARD there:** B-1a, B-7, B-10's refusal.
- **Existing tests that change number in 15609** are red too. 15609-T lists each, old and new, with the calculation; the list is part of what CI-1 is read against.

**Tests that need care**

- **Numbers in Part C** are literals worked out by hand (ruling 9). A helper that calls `EarnedToDate` proves only the wiring, and its comment says so. No row outside 15610 reads a day inside a month, except a person's own last day; otherwise it would wait for the answer without anyone seeing it.
- **C-7a** looks at the state, the stored debt, the review event *and* a refused payout request.
- **B-19c** is sent at a fixed clock on 31 March 2026, with a code published only under OK26.
- **B-22a:** the test adds a unique index of its own on `units (parent_unit_id)`, only for names starting with "B22a", and removes it afterwards. Moving a second such unit in, or lifting one by a delete, then breaks *that* index with the same error code (23505). Expected: 500, not 409.
- **B-8a** has eight held rows: "Gem", removal, the approver's section and profile creation, each answered with success and with failure.
- **15602** is proved by the old tests. A test change outside its list, or a changed expected number, is a finding.

**Where tests run.** Unit, vitest, tsc, lint, typecheck:e2e and build locally at every gate. Database classes one at a time on the private PostgreSQL 16, reported as "local PG16 green, CI-pending". The whole suite, Smoke and browser tests in the cloud only. Never locally: `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests`, `ReportingLineRepositoryTests`, Smoke (port 5432).

| Run | Content | Expected |
|---|---|---|
| **CI-1** | After W1 | As the table above |
| **CI-2** | Sprint branch after W3 | Green, with browser and Smoke tests. The demo loader's result is read for refused bookings |
| **CI-3** | K | Green |
| **Close push** | Documents only | Green |

**Close:** K, CI-3, both lenses at Step 7a against `5b59dbe8`, one close commit, the evidence PR closed, then push.

## Deliberate errors

One at a time in the finished code. The named test must fail with a fitting text. **DB** = needs the private database.

| # | Task | The error | Caught by | DB |
|---|---|---|---|---|
| M1 | 15601 | The mark ignores the status | A-2 | DB |
| M2 | 15609 | "Whole month" is not tested first | C-2: February 1.96 | |
| M3 | 15609 | The year's end is not a limit | C-5, the method's own row: 4.62 | |
| M4 | 15609 | Rounded away from zero | C-3: 4.25 | |
| M5 | 15609 | The leaving date is left out at `:1911` | C-7 | DB |
| M6 | 15609 | The leaving date is left out at `:1913` | C-7e | DB |
| M7 | 15609 | The IMMEDIATE branch comes before the termination | C-7b: 25 | DB |
| M8 | 15609 | A copy of the formula in `BalanceEndpoints.cs` | C-10 | |
| M9 | 15610 | A month under way is counted (if A) | C-4 | |
| M10 | 15604 | The check uses today only | B-19c, the acceptance | DB |
| M11 | 15604 | The check accepts drafts | B-19 | DB |
| M12 | 15604 | An e-mail left out also clears it | Ruling 37, a change of name only | DB |
| M13 | 15611 | The event is written although nothing changed | B-21 | DB |
| M14 | 15611 | The UTC day decides | B-14: 22:30 UTC | |
| M15 | 15612 | Every database error becomes 409 | B-22a | DB |
| M16 | 15605 | The count is shown when the read failed | B-1 | |
| M17 | 15605 | "Prøv igen" reads all | B-2 | |
| M18 | 15606 | The list's version is sent | B-6 | |
| M19 | 15607 | The date alone turns "Gem" on | B-16 | |
| M20 | 15608 | The opening's number is not checked in `onProfileCreated` | Ruling 32 | |
| M21 | 15608 | It is not checked when "Gem" ends | B-8a | |
| M22 | 15608 | The save sends an unread field whose value differs | B-12 | |
| M23 | 15608 | The 409's version is adopted | B-8b | |
| M24 | 15608 | The save goes on after a refusal | B-9, "ikke forsøgt" | |
| M25 | 15608 | Status 500 counts as refused | B-10 | |
| M26 | 15608 | Opened again on the old row | B-9a | |
| M27 | 15608 | The unchanged code follows the date | Ruling 38 | |
| M28 | 15608 | Creation: no answer on the unit counts as "ikke placeret" | Ruling 44 | |
| M29 | 15608 | The planned-change tick is not cleared | Ruling 45 | |
| M30 | 15608 | Only the first field of a refused request is "ikke gemt" | Ruling 43 | |

A test that does not catch its error is repaired by its `-T` role before CI-3.

## Reviews and documents

`constraint-validator` runs on every code task before its review, then Step 5a. Codex reviews 15604, 15608 and 15609 at 5a; the others at 7a.

| Task | What the reviewer must look at |
|---|---|
| **15604** | The order in K3's table, access and departed-self 403 first. No route writes a code past the check |
| **15608** | Every writer in the drawer follows the opening's number. Nothing unread or unchanged is sent |
| **15609** | Each changed number against its hand calculation. The booking limit for vacation is unchanged for a whole-year employee |
| **15611** | Access unchanged. No event without a row, and no row without an event |

**The Orchestrator writes.** *At the merge of 15609:* the documents in REF C5. *Of 15611:* the audit catalogue, `DEP-004:99`. *Of 15601 and 15611:* the API files. *At close:* QUAL-279, 308, 320, 322, 323, 324, 358, 360 to 364; 365, 366; the rehire item in ROADMAP; `FRONTEND.md`; QUALITY, sprint INDEX, `SPRINT-156.md`, the model-routing row.

## Risks, dearest first

1. **15608 rewrites how the drawer saves,** which has been wrong twice (S76, S141). The fake server refuses old versions, the hooks are done first, and M20 to M30 try the likely mistakes.
2. **15609 changes many expected numbers at once.** A real error can hide among them, so every number has its calculation, and 15602 proves first that the callers are right.
3. **The agreement-code check turns other tests red** that create people on made-up codes. CI-2 is the first run of the whole suite with it; 15604 runs the classes that create people on the private database before its merge.
4. **A row in Part C quietly depends on Question 1.** See "Tests that need care".

## Revision history

- **Draft 1**, 2026-12-24: for Step 0b.
- **Draft 2**, 2026-12-24: rulings 39 to 56. "For the Orchestrator" and the three open points are settled and removed.

| Finding (C = Codex, F = Fable) | Ruling | Where it landed |
|---|---|---|
| C1 The agreement check cannot keep its order | 42 | K3, the order table; "own record" in 15604-T and the red table |
| C2 Creation can say "ikke placeret" falsely | 44 | K6, two rows of texts; test row 44; M28 |
| C3 Requests and fields confused | 43 | K6, the request table and "Requests have outcomes"; test row 43; M30 |
| C4 The planned-change choice | 45 | K6, "A planned change"; test row 45; M29 |
| C5 Prerequisites of the worktrees | 51 | Rule 1; ledger, "Must hold"; "Tests first"; the CI-1 branch |
| C6 The tile's label waited | 49 | K2, labels; 15603; 15610 |
| C7 M3 proves nothing | 50 | K2; red table; M3 |
| F1 15602 cannot pass its gate | 48 | "What 15602 may change in tests" |
| F2 The self-change 403 comes later | 42 | As C1; the reviewer's line for 15604 |
| F3 Reasons for unit and leader | 46 | K6, `reason`; test row 46 |
| F4 The local editor's inputs | 47 | K7; 15607-T |
| F5 A swapped date is not seen | 48 | K2: today's order is kept |
| F6 The red table is not complete | 52, 53 | Red table; GATE tests named; B-22a's index |
| F7 Fixtures before the types | 52 | Waves, "the types commit" |
| F8 The demo data | 54 | 15609; CI-2 |
| F9 Other tests of the position page | 53 | 15606-T |
| Draft 1's three questions | 39 to 41 | K6, the ticks and the line on QUAL-366; 15602 and 15604 |

- **Cycle 2,** both APPROVED-WITH-WARNINGS: ruling 57, written into K6, the ledger, the tests and the CI-1 branch by the Orchestrator.
