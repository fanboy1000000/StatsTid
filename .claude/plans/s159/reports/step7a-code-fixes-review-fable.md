reviewed-by-model: claude-fable-5-2
verdict: APPROVED
reviewed-against-commit: 902676bae73c7b558309235e934c78c42092ab70
counts: 0 BLOCKER / 0 WARNING / 2 NOTE

Read-only check of `git diff cb08154a 902676ba -- src tests frontend` against rulings 41 to 43; nothing was built or run, so the new tests are read, not seen green.

**Each finding**
- **Warning, the year overview: closed.** For a vacation year waiting for review, the category now takes the days owed from the same rule as the monthly balance (`BalanceEndpoints.cs:1330-1333`), so `expiring` is 0 and `forfeitPending` false. The criterion 26 test now asserts the overview for employee, HR and leader, before and after the decision.
- **Second withdrawal: closed.** A withdrawal with no standing claim gets 422 (`VacationDebtEndpoints.cs:162`); the new test checks that the stored reason and version are untouched.
- **Mixed-role test: closed.** It reads both `items` and `cannotCompute`.
- **The at-once rule:** I checked only that ruling 41 names QUAL-386; the register row belongs to the documents half.

**What you asked me to check**
- **Leader's overview: unchanged.** For a leader the case list is empty, so the category keeps the recorded 5 and 0 owed; the test pins it.
- **People without debt, and queries: unchanged.** An empty case list gives 0, so the recorded figures stand. The overview still reads the debts once (the read moved earlier and is reused), and the summary reads once as before, so the 681-command limit needs no change.
- **Year match in `debtGivenUp`: correct.** The vacation category of year Y is the vacation year Y−1, and decided cases are sent only when `entitlementYear + 1 == year`, so the two agree.
- **Law sources, line 5: matches.** It lists the seven roots of `tools/check_law_sources.py:27-28`, and "the C# files under `src`" matches the `.cs` filter at line 232.
- **Anything new wrong:** nothing found.

NOTE: A settled year with an open debt shows it only in the top line — acceptable
In plain words: The December column of a settled year stays a dash (or the recorded lapsed days) while the top line and the monthly balance show the debt.
Invariant / Trade-off: Domain correctness against ADR-033 D6 (a settled year's category is the record).
Location: `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\BalanceEndpoints.cs:1332` (`pending &&`).
Concrete case: Mette, settled year, 3.01 owed: top line "Du har holdt 3,01 flere feriedage", December column a dash, monthly balance −3.01. Nothing on the page says days are left or about to lapse, so there is no contradiction.
Fix: none needed; if the owner wants the column to say "Skylder" here too, drop `pending &&` with `openOnly: true`.
If we skip it: The employee still reads the debt at the top of the page.

NOTE: The dash for a given-up claim is decided in the page, not by the server
In plain words: The server still sends the days owed for a given-up year waiting for review; only this page hides them.
Invariant / Trade-off: Usability; one rule in one place.
Location: `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\ArsoversigtPage.tsx:460-461, 495`.
Concrete case: Criterion 26 after "eftergivet": the category carries `daysOwed: 2.52`, the page shows a dash, and the monthly balance still shows −2.52 by ruling 40. A later screen reading the category would show "Skylder" again.
Fix: none now; move the rule to the server if a second reader appears.
If we skip it: Nothing today.
