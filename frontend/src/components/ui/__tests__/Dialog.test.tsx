// S154 TASK-15409: where the focus goes when the shared window closes. jsdom leaves the focus on a
// button that becomes disabled, and ignores `blur()` on it; a browser drops the focus, so
// `browserDrops` does it by blurring the button with `disabled` lifted for that moment.
import { useEffect, useRef, useState } from 'react'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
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
const server = {
  answer: (_stillLocked: boolean) => {},
  unlock: () => {},
  removeField: () => {},
  removeButton: () => {},
}
function Page() {
  const [locked, setLocked] = useState(false)
  const [open, setOpen] = useState(false)
  const sendButton = useRef<HTMLButtonElement>(null)
  server.answer = (stillLocked) => { setLocked(stillLocked); setOpen(true) }
  server.unlock = () => setLocked(false)
  const [field, setField] = useState(true)
  const [send, setSend] = useState(true)
  server.removeField = () => setField(false)
  server.removeButton = () => setSend(false)
  return (
    <>
      {send && <button ref={sendButton} disabled={locked} onClick={() => setLocked(true)}>Send</button>}
      {field && <input aria-label="elsewhere" />}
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

/** What a wait holds: its listeners, its observer and its timer. Set up before the window closes. */
function watch() {
  const listeners = new Set<string>()
  const observers = new Set<MutationObserver>()
  const ids = new Map<unknown, number>()
  const id = (fn: unknown) => ids.get(fn) ?? ids.set(fn, ids.size).get(fn)!
  const add = document.addEventListener.bind(document)
  const remove = document.removeEventListener.bind(document)
  vi.spyOn(document, 'addEventListener').mockImplementation((type, fn, options) => {
    listeners.add(`${type} ${id(fn)}`)
    add(type, fn, options)
  })
  vi.spyOn(document, 'removeEventListener').mockImplementation((type, fn, options) => {
    listeners.delete(`${type} ${id(fn)}`)
    remove(type, fn, options)
  })
  const { observe, disconnect } = MutationObserver.prototype
  vi.spyOn(MutationObserver.prototype, 'observe').mockImplementation(function (this: MutationObserver, ...args) {
    observers.add(this)
    observe.apply(this, args)
  })
  vi.spyOn(MutationObserver.prototype, 'disconnect').mockImplementation(function (this: MutationObserver) {
    observers.delete(this)
    disconnect.apply(this)
  })
  return () => ({ listeners: listeners.size, observers: observers.size, timers: vi.getTimerCount() })
}

const passes = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })
const nothing = { listeners: 0, observers: 0, timers: 0 }
const oneWait = { listeners: 3, observers: 1, timers: 1 }

/** The window closed while the send button is still disabled. */
async function closedWhileLocked() {
  render(<Page />)
  fireEvent.click(button('Send'))
  await browserDrops(button('Send'))
  act(() => server.answer(true))
  vi.useFakeTimers()
  const held = watch()
  fireEvent.click(button('Luk'))
  await passes(20)
  return held
}

describe('Dialog — the wait for a disabled element ends', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('the person went to a field that was then removed: enabling moves no focus', async () => {
    await closedWhileLocked()
    act(() => screen.getByRole('textbox', { name: 'elsewhere' }).focus())
    act(() => server.removeField())
    expect(document.body).toHaveFocus()
    act(() => server.unlock())
    await passes(0)
    expect(document.body).toHaveFocus()
  })

  it('enabled after more than 5 seconds: enabling moves no focus', async () => {
    await closedWhileLocked()
    await passes(5001)
    act(() => server.unlock())
    await passes(0)
    expect(document.body).toHaveFocus()
  })

  it('enabled within 5 seconds: the element gets the focus and nothing is left listening', async () => {
    const held = await closedWhileLocked()
    expect(held()).toEqual(oneWait)
    await passes(4000)
    act(() => server.unlock())
    await passes(0)
    expect(button('Send')).toHaveFocus()
    expect(held()).toEqual(nothing)
  })

  it.each<[string, () => unknown]>([
    ['focus elsewhere', () => act(() => screen.getByRole('textbox', { name: 'elsewhere' }).focus())],
    ['a key elsewhere', () => fireEvent.keyDown(document.body, { key: 'Tab' })],
    ['a pointer press elsewhere', () => fireEvent.pointerDown(document.body)],
    ['the element leaves the page', () => act(() => server.removeButton())],
    ['5 seconds', () => passes(5000)],
  ])('ends at %s, and nothing is left listening', async (_name, happens) => {
    const held = await closedWhileLocked()
    expect(held()).toEqual(oneWait)
    await happens()
    await passes(0)
    expect(held()).toEqual(nothing)
  })

  it('a newer wait ends the older one', async () => {
    const buttons = { a: null as HTMLButtonElement | null, b: null as HTMLButtonElement | null }
    const first = { get current() { return buttons.a } }
    const second = { get current() { return buttons.b } }
    let close = () => {}
    function Two() {
      const [open, setOpen] = useState(true)
      close = () => setOpen(false)
      return (
        <>
          <button ref={(el) => { buttons.a = el }} disabled>first</button>
          <button ref={(el) => { buttons.b = el }} disabled>second</button>
          <Dialog open={open} onOpenChange={setOpen} title="one" returnFocusTo={first}><p>x</p></Dialog>
          <Dialog open={open} onOpenChange={setOpen} title="two" returnFocusTo={second}><p>y</p></Dialog>
        </>
      )
    }
    render(<Two />)
    vi.useFakeTimers()
    const held = watch()
    act(() => close())
    await passes(20)
    expect(held()).toEqual(oneWait)
  })
})

/** Closes the window and moves the focus as `useFocusWhen` in `WageTypeMappingManagement` does: in a
    timeout started when the page closes it, which runs before Radix's own. */
function Moving({ named }: { named: boolean }) {
  const [open, setOpen] = useState(false)
  const [closed, setClosed] = useState(false)
  const opener = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    if (!closed) return
    const t = setTimeout(() => screen.getByRole('textbox', { name: 'field with the error' }).focus(), 0)
    return () => clearTimeout(t)
  }, [closed])
  return (
    <>
      <button ref={opener} onClick={() => setOpen(true)}>opener</button>
      <input aria-label="field with the error" />
      <Dialog open={open} onOpenChange={setOpen} title="t" returnFocusTo={named ? opener : undefined}>
        <button onClick={() => { setOpen(false); setClosed(true) }}>save</button>
      </Dialog>
    </>
  )
}

/** A window inside a window, where the outer one has the focus when the inner one has closed. */
function Caught({ named, locked }: { named: boolean; locked?: boolean }) {
  const [inner, setInner] = useState(false)
  const [closed, setClosed] = useState(false)
  const [disabled, setDisabled] = useState(false)
  const opener = useRef<HTMLButtonElement>(null)
  server.unlock = () => setDisabled(false)
  useEffect(() => {
    if (!closed) return
    const t = setTimeout(() => screen.getByRole('dialog', { name: 'outer' }).focus(), 0)
    return () => clearTimeout(t)
  }, [closed])
  return (
    <Dialog open onOpenChange={() => {}} title="outer">
      <button ref={opener} disabled={disabled} onClick={() => setInner(true)}>open inner</button>
      <Dialog open={inner} onOpenChange={setInner} title="inner" returnFocusTo={named ? opener : undefined}>
        <button onClick={() => { setInner(false); setClosed(true); setDisabled(!!locked) }}>done</button>
      </Dialog>
    </Dialog>
  )
}

describe('Dialog — the focus is somewhere else when the window closes', () => {
  it.each([
    ['what had the focus', false],
    ['the element the page names', true],
  ])('the page moved it: it stays there, not on %s', async (_name, named) => {
    const user = userEvent.setup()
    render(<Moving named={named} />)
    await user.click(button('opener'))
    await user.click(button('save'))
    await afterClose()
    expect(screen.getByRole('textbox', { name: 'field with the error' })).toHaveFocus()
  })

  it.each([
    ['what had the focus', false],
    ['the element the page names', true],
  ])('the outer window holds it: the inner one still returns it to %s', async (_name, named) => {
    const user = userEvent.setup()
    render(<Caught named={named} />)
    await user.click(button('open inner'))
    await user.click(button('done'))
    await afterClose()
    expect(button('open inner')).toHaveFocus()
  })

  it('the outer window holds it and the opener is disabled: it gets the focus once enabled', async () => {
    const user = userEvent.setup()
    render(<Caught named locked />)
    await user.click(button('open inner'))
    await user.click(button('done'))
    await afterClose()
    act(() => server.unlock())
    await waitFor(() => expect(button('open inner')).toHaveFocus())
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
