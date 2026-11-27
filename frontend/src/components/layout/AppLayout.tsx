import { Suspense } from 'react'
import { Outlet } from 'react-router'
import { RouteErrorBoundary } from './RouteErrorBoundary'
import { Header } from './Header'
import { TopNav } from './TopNav'
import { Sidebar } from './Sidebar'
import styles from './AppLayout.module.css'

export function AppLayout() {
  return (
    <div className={styles.layoutRoot}>
      <Header />
      <TopNav />
      <div className={styles.body}>
        <Sidebar />
        <main className={styles.main}>
          <div className={styles.mainInner}>
            {/* S125 / TASK-12504 (F3): the route chunks load here, INSIDE the shell, so the
                header/nav/sidebar stay put and only this region swaps — the page never blanks.
                The fallback is deliberately a non-blocking, empty placeholder rather than a spinner.
                When it shows depends on the router and React: React Router runs every navigation in
                startTransition, so a navigation keeps the previous page on screen until the next
                chunk arrives and never shows this fallback (the boundary is already revealed); only
                the first load of a lazy route shows it, and React 19 then holds it for at least
                ~300 ms (FALLBACK_THROTTLE_MS) even when the chunk is ready sooner. A spinner there
                would read as a flash of broken UI: performance finding F6, S149 TASK-14914. */}
            {/* S126 / W4: the boundary sits OUTSIDE the Suspense so it catches a rejected dynamic
                import — which surfaces as a throw from the lazy component, not as a fallback that
                never resolves. Inside it, the boundary would never see the error. */}
            <RouteErrorBoundary>
              <Suspense fallback={<div className={styles.routeFallback} aria-busy="true" aria-live="polite" />}>
                <Outlet />
              </Suspense>
            </RouteErrorBoundary>
          </div>
        </main>
      </div>
    </div>
  )
}
