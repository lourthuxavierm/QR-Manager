import type { ConditionType, RuleCondition, TestResult, VisitorRule } from './api';

export const MAX_RULES = 20;
export const MAX_CONDITIONS = 5;

export const CONDITION_LABELS: Record<ConditionType, string> = {
  device: 'Device', operating_system: 'Operating system', country: 'Country', language: 'Language', weekday: 'Day of the week', time: 'Time of day',
};
export const CONDITION_TYPES = Object.keys(CONDITION_LABELS) as ConditionType[];

export const DEVICES: Record<string, string> = { mobile: 'Phone', tablet: 'Tablet', desktop: 'Computer' };
export const SYSTEMS: Record<string, string> = { ios: 'iOS (iPhone, iPad)', android: 'Android', windows: 'Windows', macos: 'macOS', chromeos: 'ChromeOS', linux: 'Linux' };
const WEEKDAYS: Record<string, string> = { mon: 'Monday', tue: 'Tuesday', wed: 'Wednesday', thu: 'Thursday', fri: 'Friday', sat: 'Saturday', sun: 'Sunday' };

const COUNTRIES = ('AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ BR BS BT BV BW BY BZ CA CC CD CF CG CH CI CK CL CM CN CO CR CU CV CW CX CY CZ '
  + 'DE DJ DK DM DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR GA GB GD GE GF GG GH GI GL GM GN GP GQ GR GS GT GU GW GY HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP '
  + 'KE KG KH KI KM KN KP KR KW KY KZ LA LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ MR MS MT MU MV MW MX MY MZ NA NC NE NF NG NI NL NO NP NR NU NZ OM '
  + 'PA PE PF PG PH PK PL PM PN PR PS PT PW PY QA RE RO RS RU RW SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV SX SY SZ TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ '
  + 'UA UG UM US UY UZ VA VC VE VG VI VN VU WF WS YE YT ZA ZM ZW').split(' ');
const LANGUAGES = 'en hi bn te mr ta ur gu kn ml or pa as ne si ar zh ja ko th vi id ms fr de es pt it nl ru uk pl tr fa he sw'.split(' ');

const regionNames = new Intl.DisplayNames(['en'], { type: 'region' });
const languageNames = new Intl.DisplayNames(['en'], { type: 'language' });
export const countryName = (code: string) => regionNames.of(code) ?? code;
export const languageName = (code: string) => languageNames.of(code) ?? code;
const byName = (name: (code: string) => string) => (a: string, b: string) => name(a).localeCompare(name(b));
export const COUNTRY_CODES = COUNTRIES.sort(byName(countryName));
export const LANGUAGE_CODES = LANGUAGES.sort(byName(languageName));

export function optionsFor(type: ConditionType): string[] {
  switch (type) {
    case 'device': return Object.keys(DEVICES);
    case 'operating_system': return Object.keys(SYSTEMS);
    case 'weekday': return Object.keys(WEEKDAYS);
    case 'country': return COUNTRY_CODES;
    case 'language': return LANGUAGE_CODES;
    case 'time': return [];
  }
}

export function valueLabel(type: ConditionType, value: string): string {
  if (type === 'country') return countryName(value);
  if (type === 'language') return languageName(value);
  return { ...DEVICES, ...SYSTEMS, ...WEEKDAYS }[value] ?? value;
}

/** "Country is India or Singapore". */
export function describeCondition(c: RuleCondition): string {
  if (c.type === 'time') return `Time is ${c.from} to ${c.to}${(c.to ?? '') < (c.from ?? '') && c.to !== '00:00' ? ' the next day' : ''}`;
  return `${CONDITION_LABELS[c.type]} is ${(c.values ?? []).map((v) => valueLabel(c.type, v)).join(' or ')}`;
}

export const newCondition = (type: ConditionType): RuleCondition => (type === 'time' ? { type, from: '09:00', to: '18:00' } : { type, values: [] });

/** What still has to be filled in, or null. The server checks everything again. */
export function ruleProblem(conditions: RuleCondition[]): string | null {
  if (!conditions.length) return 'Add at least one condition.';
  for (const c of conditions) {
    if (c.type === 'time' ? !c.from || !c.to || c.from === c.to : !c.values?.length) return c.type === 'time' ? 'Enter two different times.' : `Choose at least one value for “${CONDITION_LABELS[c.type]}”.`;
  }
  return null;
}

export function moveRule(rules: VisitorRule[], index: number, step: -1 | 1): VisitorRule[] {
  const next = [...rules];
  const [rule] = next.splice(index, 1);
  if (rule) next.splice(index + step, 0, rule);
  return next;
}

export function describeResult(r: TestResult): string {
  if (r.outcome === 'redirect') {
    const why = r.schedule !== 'open' ? `outside the schedule, the fallback link` : r.ruleName ? `rule “${r.ruleName}”` : 'no rule matches, the normal destination';
    return `Opens ${r.url} (${why}).${r.asksPassword ? ' The visitor enters the password first.' : ''}`;
  }
  switch (r.outcome) {
    case 'not_started': return 'Shows the “not available yet” page.';
    case 'ended': return 'Shows the “has ended” page.';
    case 'paused': return 'Shows the “paused” page, because the code is paused.';
    case 'archived': return 'Shows the “no longer used” page, because the code is archived.';
    case 'blocked': return `Shows the “blocked” page${r.ruleName ? `, because the link of rule “${r.ruleName}” is blocked` : ''}.`;
    default: return 'Shows an error page. Try again in a minute.';
  }
}
