import { useState } from 'react'
import { QualifyScreen } from './qualify/QualifyScreen'
import { TodayScreen } from './today/TodayScreen'
import './App.css'

type Screen = 'today' | 'qualify'

function App() {
  const [screen, setScreen] = useState<Screen>('today')

  return (
    <>
      <header className="topbar">
        <h1>Sales Rep Workbench</h1>
        <nav aria-label="Screens">
          <button
            type="button"
            aria-current={screen === 'today' ? 'page' : undefined}
            onClick={() => setScreen('today')}
          >
            Today
          </button>
          <button
            type="button"
            aria-current={screen === 'qualify' ? 'page' : undefined}
            onClick={() => setScreen('qualify')}
          >
            Qualify
          </button>
        </nav>
      </header>
      <main>{screen === 'today' ? <TodayScreen /> : <QualifyScreen />}</main>
    </>
  )
}

export default App
