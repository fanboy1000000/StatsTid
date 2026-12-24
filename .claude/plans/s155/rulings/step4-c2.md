# S155, Step 4 cycle 2: rulings (Orchestrator, 2026-12-24)

Both APPROVED-WITH-WARNINGS (Codex 0/4/0, Fable 0/1/4). The requirements stand as draft 2 with these rulings; they go into the plan, no draft 3.

1. **15506 (both).** It is merged to the *sprint's* branch first and alone. The sprint is not closed or pushed to master with the refusal but without
   the row that lets a person clear such hours. If the row is cut, the refusal is reverted and the test helper stays. Worktrees start
   from the sprint's branch (`s155-w0`), named by its sha in each brief.
2. **The login default (both).** It refuses when in doubt. Only two things are exempt: no endpoint at all, and the framework's own stand-ins for a
   wrong method or content type, recognised narrowly. Anything else that can run needs login or an explicit open mark. A test adds
   an unmarked route of ours, GET and POST, and proves that it does not run without login. The security consult chooses how.
3. **D-4 (Fable).** The six calls are run on `c50530d1` before the code, and the literal statuses and row counts written into the test.
4. **B-2 (Codex).** Order: one's own approved month, exported or not, is 403. The payroll 409 is shown on another person's approved and exported month.
5. **B1's details (Fable).** Wrong status on one's own month: Employee 403 as today, every other role 409. A switched-off person's own month gives the
   departed sentence, so that check comes before the validator. An approval in between gives 409; the comment at `ApprovalEndpoints.cs:2207-2214` is rewritten.
6. **A4 (Codex).** The time limit retires the read: after it, a late answer opens no dialog and starts nothing. It may still refresh the figures of the
   month on screen, as the late answer after a successful send does today, if no newer answer has come. Tested with late success and late failure, without navigation.
7. **A-10** is a GUARD with a deliberate error of its own.
