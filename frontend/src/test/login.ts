/** A stored login, as after "Log ind": the page sends nothing without one. */
export function storeTestLogin(sub = 'emp001', iat = 1): string {
  const claims = { sub, role: 'Employee', agreement_code: 'AC', org_id: 'STY01', scopes: '[]', exp: 4102444800, iat }
  const token = `h.${btoa(JSON.stringify(claims))}.s`
  localStorage.setItem('statstid_token', token)
  return token
}
