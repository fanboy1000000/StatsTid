# Rulings during W0 (tests first)

1. **C8, the refusal text for særlige feriedage** (15315-T, found). "Today's body" names §24, which is ordinary holiday's rule. For særlige feriedage the sentence begins "The payout line was already staged…"; the rest and the five
   fields are the same. Ordinary holiday is unchanged. The test follows (Orchestrator, small change).
2. **C7 wins over REF section 5** (15310-T): `exportId` is null, not empty, when no record was written. REF corrected.
3. **C6** (15311-T, found): the stand-in's lock covers the GET as well.
4. **C5** (15311-T): the sender is registered with `AddHostedService<PayrollDeliverySender>()`; both test hosts remove it.
5. **C9** (15316-T): `oldestAnchor` is the Copenhagen date of the oldest item's `waitingSince`.
6. **C9, the tile's remaining words** (15317-T): kind is "Måned" (EXPORT), "Rettelse" (CORRECTION) or "Udbetaling" (PAYOUT). An event that could not be read: "Kan ikke læses" where the name would be. Entitlement types use the
   labels the folder already has. A message not tried yet shows "Venter på at blive sendt" (C9 wins over REF). Colour and count label as the neighbours. Told the owner with the other texts.
7. **15317 also gets the comment in `ProcessTile.tsx`** that says ten tiles.
