import React from 'react'
import ReactDOM from 'react-dom/client'
import '@fontsource/ibm-plex-sans/400.css'
import '@fontsource/ibm-plex-sans/500.css'
import '@fontsource/ibm-plex-sans/600.css'
import '@fontsource/ibm-plex-sans/700.css'
import './styles/tokens.css'
import './styles/global.css'
import { App } from './App'

function startApp() {
  ReactDOM.createRoot(document.getElementById('root')!).render(
    <React.StrictMode>
      <App />
    </React.StrictMode>,
  )
}

// Test mode only (`npm run dev:test`): the panel starts first and starts the app. `__TESTPANEL__`
// is a literal `false` in every production build, so the bundler drops this branch.
if (__TESTPANEL__) {
  void import('./testpanel/start').then(m => m.startPanel(startApp))
} else {
  startApp()
}
