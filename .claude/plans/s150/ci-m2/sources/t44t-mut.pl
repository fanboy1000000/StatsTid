# usage: perl t44t-mut.pl <root> <id>   - applies ONE mutation (keep the API, break one behaviour); dies unless it applies once.
# The sources are CRLF: each file is edited with LF line ends and written back as it was.
use strict; use warnings;
my ($root, $id) = @ARGV;
my $FLO = "$root/src/Integrations/StatsTid.Integrations.Payroll/Services/FlexLedgerOpening.cs";
my $PCS = "$root/src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs";
sub rd { my ($f) = @_; local $/; open my $h, '<:raw', $f or die "$f: $!"; my $t = <$h>; close $h;
  my $crlf = ($t =~ /\r\n/) ? 1 : 0; $t =~ s/\r\n/\n/g; return ($t, $crlf); }
sub wr { my ($f, $t, $crlf) = @_; $t =~ s/\n/\r\n/g if $crlf; open my $h, '>:raw', $f or die; print $h $t; close $h; }
sub edit { my ($f, $from, $to) = @_; my ($t, $crlf) = rd($f);
  my $n = () = $t =~ /\Q$from\E/g; die "$id: expected one match in $f, found $n\n" unless $n == 1;
  $t =~ s/\Q$from\E/$to/; wr($f, $t, $crlf); }
my $sSkip = "                // S's link is never re-derived (case 1): only its stretches are compared.\n";
my %m = (
 # M-26: the walk compares P's stretches only.
 'M-26' => sub { edit($FLO, "                if (membershipTimeline is not null)\n", "                if (membershipTimeline is not null && x == p)\n") },
 # M-28: the ledger-start month S left out of the comparison (the loop starts after S).
 'M-28' => sub { edit($FLO, "for (var x = s; x <= p; x = x.AddMonths(1))", "for (var x = s.AddMonths(1); x <= p; x = x.AddMonths(1))") },
 # M-42: the stretch comparison also visits months with no EMPLOYED day (the skip moved below the stretch compare).
 'M-42' => sub {
   edit($FLO, "                if (!EmployedIn(x, windows))\n                    continue;\n", "");
   edit($FLO, $sSkip, "                if (!EmployedIn(x, windows))\n                    continue;\n\n" . $sSkip) },
 # M-27: admission's timeline built with the employment dates (off from the window's start to the hire).
 'M-27' => sub { edit($PCS, "var membershipTimeline = BuildMembershipTimeline(histories.HrFacts, membershipWindow.From, membershipWindow.To);",
   "var membershipTimeline = BuildMembershipTimeline(histories.HrFacts.Concat((windows ?? Array.Empty<EmploymentWindow>()).Where(w => w.Start is { } h && h > membershipWindow.From).Select(w => new HrFactsMembershipRow(membershipWindow.From, w.Start, false))).ToList(), membershipWindow.From, membershipWindow.To);") },
 # 15044-T/L-1: admission reads the HR facts again for its timeline (a second read).
 'L-1' => sub { edit($PCS, "var membershipTimeline = BuildMembershipTimeline(histories.HrFacts, membershipWindow.From, membershipWindow.To);",
   "var membershipTimeline = BuildMembershipTimeline(await RequireEmployeeHrFactsReader().GetMembershipRowsAsync(plan.EmployeeId, ct), membershipWindow.From, membershipWindow.To);") },
 # 15044-T/L-2: the stretch comparison removed from the walk (never true: x >= s).
 'L-2' => sub { edit($FLO, "                if (membershipTimeline is not null)\n", "                if (membershipTimeline is not null && x < s)\n") },
 # 15044-T/L-3: the stretch refusal's body carries a text.
 'L-3' => sub { edit($FLO, "FlexLedgerRefusalException.PriorMonthStale, x, PriorMonthStaleSentence,\n                            \$\"The month {Format(m)} cannot be opened: the recorded month {Format(x)} was paid on the \" +",
   "FlexLedgerRefusalException.PriorMonthStale, x, PriorMonthStaleSentence + \" \" + today,\n                            \$\"The month {Format(m)} cannot be opened: the recorded month {Format(x)} was paid on the \" +") },
 # 15044-T/L-5: the walk compares the stretches of every record, raw included (the raw skip moved below the compare).
 'L-5' => sub {
   edit($FLO, "if (!index.TryGetRecord(x, out var recordX) || !recordX.IsLedgerRecord)\n                    continue;", "if (!index.TryGetRecord(x, out var recordX))\n                    continue;");
   edit($FLO, $sSkip, "                if (!recordX.IsLedgerRecord)\n                    continue;\n\n" . $sSkip) },
 # 15044-T/L-6: the recheck re-runs the walk of the links alone (no timeline).
 'L-6' => sub { edit($PCS, "var decision = FlexLedgerOpening.Derive(\n                monthStart, records, windows, membershipTimeline, membershipTimelineEnd);",
   "var decision = FlexLedgerOpening.Derive(\n                monthStart, records, windows);") },
 # 15044-T/L-7: the recheck's ledger-start arm removed (never true).
 'L-7' => sub { edit($PCS, "if (ledgerStart is { } s && s < membershipTimeline[0].From)", "if (ledgerStart is { } s && s < DateOnly.MinValue)") },
 # 15044-T/L-8: a missing timeline falls back to the walk of the links alone instead of the defect throw.
 'L-8' => sub { edit($PCS, "            throw new InvalidOperationException(\n                \$\"PeriodCalculationService.RecheckFlexOpeningUnderLockAsync: the opening the calculation of employee \" +",
   "            if (FlexLedgerOpening.Derive(monthStart, records, windows).Opening is { } fallback && fallback.SamePairAs(used))\n                return;\n            throw new InvalidOperationException(\n                \$\"PeriodCalculationService.RecheckFlexOpeningUnderLockAsync: the opening the calculation of employee \" +") },
);
# 15044-T/L-4: the link compared before the stretches: a month whose link differs is reported by its link, the stretch refusal
# firing only when the link agrees (S, whose link is never re-derived, keeps the stretch refusal).
$m{"L-4"} = sub { edit($FLO, "if (!string.Equals(recordX.FlexMembershipStretches, today, StringComparison.Ordinal))",
  "if (!string.Equals(recordX.FlexMembershipStretches, today, StringComparison.Ordinal) && (x == s || DeriveLinkCore(x, index, windows, null).Opening is not { } lk || (lk.Balance == recordX.OpeningBalance && lk.Provenance == recordX.Provenance)))") };
die "unknown mutation $id\n" unless $m{$id};
$m{$id}->(); print "applied $id\n";
