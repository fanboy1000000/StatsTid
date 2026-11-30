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
                It shows on first load AND on navigation to a page whose chunk is not loaded yet:
                RouteErrorBoundary is keyed on location.pathname (RouteErrorBoundary.tsx:82), so
                every navigation to a different path remounts it and this Suspense, which is then
                a NEW boundary, not an already-revealed one, and React commits it with its fallback.
                React 19 holds the fallback for at least ~300 ms (FALLBACK_THROTTLE_MS) even when
                the chunk is ready sooner. A page whose chunk is already loaded swaps in with no
                placeholder. React Router's startTransition for navigations does not change this,
                because the boundary is new on each path. If the key is removed or changed, this
                behaviour changes with it (performance finding F6; S149 TASK-14914). */}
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
