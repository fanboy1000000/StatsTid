const fs = require('fs');
const [,, id, root] = process.argv;
function edit(rel, fn) { const p = root + '/' + rel; const t = fs.readFileSync(p, 'utf8'); const u = fn(t); if (u === t) { console.error('MUTATION DID NOT APPLY: ' + id); process.exit(2); } fs.writeFileSync(p, u); }
const V = 'src/Backend/StatsTid.Backend.Api/Validators/ProfileAlignmentValidator.cs';
if (id === 'L-1') edit(V, t => t.replace('&& p.FlexDailyCreditCapHours < FullTimeDayNormHours)', '&& false)'));
if (id === 'L-2') edit(V, t => t.replace('p.FlexAboveCapAction, "FORFEIT", "PAY_1_1")', 'p.FlexAboveCapAction, "FORFEIT")'));
if (id === 'L-3') edit(V, t => t.replace('&& p.FlexDailyCreditCapHours < FullTimeDayNormHours)', '&& p.FlexDailyCreditCapHours <= FullTimeDayNormHours)'));
if (id === 'L-4') edit(V, t => t.replace(/if \(CheckNumber\((errors, nameof\(p\.FlexDailyCreditCapHours\)[^)]*)\)([^\r\n]*)\r?\n\s*&& p\.FlexDailyCreditCapHours < FullTimeDayNormHours\)/, 'CheckNumber($1);$2\n        if (p.FlexDailyCreditCapHours < FullTimeDayNormHours)'));
if (id === 'L-5') edit('src/SharedKernel/StatsTid.SharedKernel/Events/RoleConfigOverrideCreated.cs', t => t.replace('    public decimal? WeeklyNormHours { get; init; }', '    public decimal? WeeklyNormHours { get; init; }\n    public decimal? MaxFlexBalance { get; init; }'));
if (id === 'M-30') edit('src/Infrastructure/StatsTid.Infrastructure/LocalAgreementProfileMigrator.cs', t => t.replace(/\r?\n\s*\|\| string\.Equals\(configKey, RetiredFlexCapKey, StringComparison\.Ordinal\)\)/, ')'));
console.log('applied ' + id);
const P = 'src/Infrastructure/StatsTid.Infrastructure/PositionOverrideRepository.cs';
if (id === 'T-1') edit(P, t => t.replace('ORDER BY v.applies_from DESC, v.recorded_at DESC, v.version_id DESC\n        LIMIT 1\n        """;\n\n    private static async', 'ORDER BY v.applies_from DESC, v.recorded_at ASC, v.version_id ASC\n        LIMIT 1\n        """;\n\n    private static async'));
if (id === 'T-2') edit(P, t => t.replace('v.state AS status, v.norm_period_weeks, v.weekly_norm_hours,\n               h.created_by', 'h.status AS status, h.norm_period_weeks, h.weekly_norm_hours,\n               h.created_by'));
if (id === 'T-3') edit(P, t => t.replace('weekly_norm_hours = @weeklyNormHours,', 'weekly_norm_hours = weekly_norm_hours,'));
if (id === 'T-1b') edit(P, t => t.replace('v.recorded_at DESC, v.version_id DESC\r\n        LIMIT 1\r\n        """;', 'v.recorded_at ASC, v.version_id ASC\r\n        LIMIT 1\r\n        """;').replace('v.recorded_at DESC, v.version_id DESC\n        LIMIT 1\n        """;', 'v.recorded_at ASC, v.version_id ASC\n        LIMIT 1\n        """;'));
if (id === 'T-2b') edit(P, t => t.replace(/v\.state AS status, v\.norm_period_weeks, v\.weekly_norm_hours,(\r?\n\s+)h\.created_by/, 'h.status AS status, h.norm_period_weeks, h.weekly_norm_hours,$1h.created_by'));
