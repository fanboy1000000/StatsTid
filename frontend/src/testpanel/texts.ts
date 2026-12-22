// Every text the test panel shows (PC-8). Plain strings only: the boundary script's term list
// (frontend/scripts/check-build-boundary.mjs) must cover each one that only the panel shows, and a
// vitest case checks that it does. A text that carries a name is put together in panel code from
// these constants. The cast's names, role labels and uses are data (testpanel-cast.json), not texts.

/** The blank page the dev server serves for a switch. A constant here so the boundary search finds it. */
export const BLANK_PAGE_PATH = '/__test/'

export const PANEL_TITLE = 'Testpanel'
export const STRIP_SIGNED_IN_AS = 'Testpanel: logget ind som'
export const STRIP_NOBODY = 'Testpanel: ingen er logget ind'
export const CAST_GROUP_LABEL = 'Testpanel: demobrugere'

export const OTHER_USER_LABEL = 'Anden demobruger'
export const OTHER_USER_BUTTON = 'Skift til anden demobruger'
export const NOT_A_DEMO_USER = 'Testpanel: kun demobrugere kan vælges (brugernavnet begynder med demo_)'
export const SWITCH_TO_LEADER = 'Skift til min leder'
export const BACK_TO_EMPLOYEE = 'Tilbage til medarbejderen'

export const SWITCHING = 'Skifter bruger'
export const SWITCH_STOPPED = 'Skiftet er stoppet'
export const SWITCH_ANYWAY = 'Skift alligevel'
export const STOP_REASON_FLUSH = 'Det der ventede på at blive gemt, er ikke gemt'
export const STOP_REASON_WRITE = 'En ændring siden appen blev indlæst er afvist, mislykket eller uden svar'
/** A text the product also shows ("Bliv på siden", Header.tsx): not on the boundary list. */
export const STAY = 'Bliv på siden'

export const SECOND_TAB = 'StatsTid er allerede åben i en anden fane'

export const RENEWING = 'Fornyer login …'
export const RENEWAL_FAILED = 'Login kunne ikke fornyes'
/** A text the product also shows (CalendarErrorScreen.tsx): not on the boundary list. */
export const RENEWAL_RETRY = 'Prøv igen'

export const BLANK_FAILED = 'Skiftet mislykkedes'
export const BLANK_TO_LOGIN = 'Til login-siden'

export const CAST_LOGIN_INTRO = 'Adgangskode for alle demobrugere'
export const CAST_NOTE_MONTH =
  'Demodata ligger i den forrige måned (seneste afsluttede måned) — skift til den i Godkend tid, Mine perioder og Årsoversigt for at se registreringer og indsendte perioder.'
export const CAST_NOTE_ROLES =
  'Højere roller ser også alle lavere faner, men Godkend tid viser kun dit eget team — admin-roller uden eget team ser derfor en tom godkendelsesliste.'
export const FILL_LOGIN_AS = 'Udfyld login som'
