// The login page's cast list (behind the gate): click-to-fill, the tester still presses "Log ind".
import { cast } from './cast'
import * as t from './texts'
import styles from './castList.module.css'

export default function CastList({ onPick }: { onPick: (username: string, password: string) => void }) {
  return (
    <div className={styles.cast}>
      <p className={styles.heading}>{t.PANEL_TITLE}</p>
      <p className={styles.intro}>
        {t.CAST_LOGIN_INTRO}: <code className={styles.code}>{cast.demoPassword}</code>
      </p>
      <ul className={styles.list}>
        {cast.people.map(p => (
          <li key={p.username}>
            <button
              type="button"
              className={styles.person}
              onClick={() => onPick(p.username, cast.demoPassword)}
              aria-label={`${t.FILL_LOGIN_AS} ${p.name} (${p.username})`}
            >
              <span className={styles.head}>
                <span className={styles.role}>{p.name} · {p.roleLabel}</span>
                <code className={styles.user}>{p.username}</code>
              </span>
              <span className={styles.use}>{p.use}</span>
            </button>
          </li>
        ))}
      </ul>
      <p className={styles.note}>{t.CAST_NOTE_MONTH}</p>
      <p className={styles.note}>{t.CAST_NOTE_ROLES}</p>
    </div>
  )
}
