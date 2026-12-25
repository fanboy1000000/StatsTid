reviewed-by-model: claude-fable-5-2
verdict: APPROVED

Verification of the fixes on `s159-w0`: `e3dea4be`, `cfd63546`, `575ba370`, `2f0f18f3`, `4c07f77b`, with rulings 39 and 40, criteria 26 and 27, and the reworded D6 amendment. I read the commits and ran nothing. Counts: 0 BLOCKER, 0 WARNING, 3 NOTE.

**Closed.**
- **C2:** a year waiting for review now shows the days owed to the employee and HR (`E/BalanceEndpoints.cs`, `DebtShownAsync`). A leader's read never reaches the reader, so the leader keeps the recorded number. Criterion 26 states my case with its numbers (−2.52, and 5 for the leader).
- **Ruling 40** goes further and is right: after a decision the recorded number of such a year would again say "5 days left" to somebody who owed days. The code does it with `openOnly` false for that state only.
- **Leaving year:** a row that already holds its own debt is not looked up a second time, so it cannot be doubled.
- **D1:** the tile shows "N kunne ikke beregnes" under the count; criterion 27.
- **D3:** a new debt after a withdrawn claim reads "Kravet blev trukket tilbage. Medarbejderen skylder nu 2,12 dage."
- **`4c07f77b`** only moves a test onto the shared SQL helper.

**Does D6 say what the code does?**
- **Settled:** yes. Minus for the employee and HR while the case is waiting or changed; the recorded 0 for everybody while a decision stands on the same numbers; a leader always gets the recorded number.
- **Waiting for review:** yes, with one loose sentence (N2).
- **Not settled:** it is not mentioned (N1).

NOTES
- N1: the amendment is silent on a year that is not settled. The code shows the live number there to everybody, the leader included, before and after a decision. With the close off, that is every year today. One sentence would make D6 cover all three states and match what ruling 39 tells the owner.
- N2: "A year waiting for review keeps the minus" follows a sentence about "everybody". Add "for the employee and HR; a leader keeps the recorded number", as criterion 26 says.
- N3: in a year waiting for review, the minus now stays after "eftergivet" as well, with no end. It is true, since the days were taken, and the overview line names the decision. But HR can still forfeit the 5 flagged days that no longer exist; that is the correction list's job. A line in HRP-034 would keep the link visible.

Nothing new is wrong. Model: claude-fable-5-2. Only lens this cycle; Codex reviews on 30 December.
