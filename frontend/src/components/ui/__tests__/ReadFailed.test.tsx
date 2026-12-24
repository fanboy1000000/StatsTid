import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ReadFailed } from '..'

describe('ReadFailed', () => {
  it('says as an alert what could not be read', () => {
    render(<ReadFailed what="Medarbejdere" onRetry={() => {}} busy={false} />)
    expect(screen.getByRole('alert')).toHaveTextContent('Medarbejdere kunne ikke hentes.')
  })

  it('reads again on "Prøv igen"', async () => {
    const onRetry = vi.fn()
    render(<ReadFailed what="Brugere" onRetry={onRetry} busy={false} />)
    await userEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    expect(onRetry).toHaveBeenCalledOnce()
  })

  it('has the button off while busy', async () => {
    const onRetry = vi.fn()
    render(<ReadFailed what="Brugere" onRetry={onRetry} busy />)
    const button = screen.getByRole('button', { name: 'Prøv igen' })
    expect(button).toBeDisabled()
    await userEvent.click(button)
    expect(onRetry).not.toHaveBeenCalled()
  })

  it('gives the focus back to the button after a read that failed again', async () => {
    const { rerender } = render(<ReadFailed what="Brugere" onRetry={() => {}} busy={false} />)
    const button = screen.getByRole('button', { name: 'Prøv igen' })
    await userEvent.click(button)
    button.blur() // a browser drops the focus of a button that is disabled; jsdom does not
    rerender(<ReadFailed what="Brugere" onRetry={() => {}} busy />)
    expect(document.body).toHaveFocus()
    rerender(<ReadFailed what="Brugere" onRetry={() => {}} busy={false} />)
    expect(button).toHaveFocus()
  })
})
