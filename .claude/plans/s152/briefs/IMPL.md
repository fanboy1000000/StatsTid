**How you work with the tests on your branch**
- They were written first, from the requirements, by someone who has not seen your solution. Do not change what they assert. If one is wrong, or a contract cannot be met, report it and stop on that item.
- At the end every RED Unit and vitest test passes, every GUARD still passes, and the GATE tests compile. Docker tests are CI-pending: read each one and check by hand that your change satisfies it.
- Run each mutation named by a Unit or vitest test: make the one error, see the named assertion fail, undo it. Report each with the failure text. List the mutations that need a database, with the exact edit, for the Orchestrator to run.
- Before you finish: the whole solution builds; Unit and DemoSeed are green; any frontend change passes `npx tsc --noEmit`, `npm run lint` and vitest.
- Every write keeps its audit row and event. Comments say what is true now; history goes in the commit.
