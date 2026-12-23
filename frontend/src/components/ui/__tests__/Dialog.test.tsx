// S154 TASK-15409: where the focus goes when the shared window closes. jsdom leaves the focus on a
// button that becomes disabled, and ignores `blur()` on it; a browser drops the focus, so
// `browserDrops` does it by blurring the button with `disabled` lifted for that moment.
import { useRef, useState } from 'react'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Dialog } from '../Dialog'

const button = (name: string) => screen.getByRole('button', { name, hidden: true })
const browserDrops = (el: HTMLElement) => act(() => {
  el.removeAttribute('disabled')
  el.blur()
  el.setAttribute('disabled', '')
})
/** Radix returns the focus in a timeout after the window has left the page. */
const afterClose = () => act(() => new Promise<void>((r) => setTimeout(r, 20)))

/** A page whose send button is locked while the request runs, as `SkemaPage`'s is. */
const server = { answer: (_stillLocked: boolean) => {}, unlock: () => {} }
function Page() {
  const [locked, setLocked] = useState(false)
  const [open, setOpen] = useState(false)
  const sendButton = useRef<HTMLButtonElement>(null)
  server.answer = (stillLocked) => { setLocked(stillLocked); setOpen(true) }
  server.unlock = () => setLocked(false)
  return (
    <>
      <button ref={sendButton} disabled={locked} onClick={() => setLocked(true)}>Send</button>
      <input aria-label="elsewhere" />
      <Dialog open={open} onOpenChange={setOpen} title="t" returnFocusTo={sendButton}>
        <p>x</p>
      </Dialog>
    </>
  )
}

async function sendAndClose(stillLocked: boolean) {
  const user = userEvent.setup()
  render(<Page />)
  await user.click(button('Send'))
  await browserDrops(button('Send'))
  expect(document.body).toHaveFocus()
  act(() => server.answer(stillLocked))
  await user.click(button('Luk'))
  await afterClose()
  return user
}

describe('Dialog — the element the page names', () => {
  it('gets the focus, though it was not focused when the window opened', async () => {
    await sendAndClose(false)
    expect(button('Send')).toHaveFocus()
  })

  it('still disabled at closing: gets the focus once it is enabled', async () => {
    await sendAndClose(true)
    expect(button('Send')).toBeDisabled()
    act(() => server.unlock())
    await waitFor(() => expect(button('Send')).toHaveFocus())
  })

  it('still disabled at closing: takes nothing from where the person has gone meanwhile', async () => {
    const user = await sendAndClose(true)
    await user.click(screen.getByRole('textbox', { name: 'elsewhere' }))
    act(() => server.unlock())
    await afterClose()
    expect(screen.getByRole('textbox', { name: 'elsewhere' })).toHaveFocus()
  })
})

describe('Dialog — the default, what had the focus', () => {
  it('an opener removed while the window is open: the window closes and nothing else is focused', async () => {
    const user = userEvent.setup()
    function Removing() {
      const [open, setOpen] = useState(false)
      const [gone, setGone] = useState(false)
      return (
        <>
          {!gone && <button onClick={() => setOpen(true)}>opener</button>}
          <Dialog open={open} onOpenChange={setOpen} title="t">
            <button onClick={() => setGone(true)}>remove the opener</button>
          </Dialog>
        </>
      )
    }
    render(<Removing />)
    await user.click(button('opener'))
    await user.click(button('remove the opener'))
    await user.click(button('Luk'))
    await afterClose()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(document.body).toHaveFocus()
  })

  it('a window opened from inside another gives the focus back into it, and that one to the page', async () => {
    const user = userEvent.setup()
    function Nested() {
      const [outer, setOuter] = useState(false)
      const [inner, setInner] = useState(false)
      return (
        <>
          <button onClick={() => setOuter(true)}>open outer</button>
          <Dialog open={outer} onOpenChange={setOuter} title="outer">
            <button onClick={() => setInner(true)}>open inner</button>
            <Dialog open={inner} onOpenChange={setInner} title="inner">
              <p>x</p>
            </Dialog>
          </Dialog>
        </>
      )
    }
    render(<Nested />)
    await user.click(button('open outer'))
    await user.click(button('open inner'))

    await user.keyboard('{Escape}')
    await afterClose()
    expect(screen.queryByRole('dialog', { name: 'inner' })).not.toBeInTheDocument()
    expect(button('open inner')).toHaveFocus()

    await user.keyboard('{Escape}')
    await afterClose()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(button('open outer')).toHaveFocus()
  })
})
