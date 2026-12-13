import type { ReactNode } from 'react'
import { APP_STORE_URL } from './appStore.ts'

// The server's permanent demo session (appsettings.json, DemoSession:InviteCode): DW loops around
// Wellington all day, and the watcher map shows it to anyone, no app or account.
const DEMO_WATCH_URL = '/code/ABC123'

// The public home page. It borrows the app's start-screen signs: square, flat, Space Mono titles,
// navy / orange / cream. A promise sign on top, then two doors (crew, and organising a group).
export default function LandingPage() {
  return (
    <main className="dw">
      <style>{css}</style>

      <header className="dw-top">
        <a href="#top" className="dw-mark">
          <img src="/landing/assets/app-icon.png" alt="" />
          dot-watcher
        </a>
        <nav className="dw-links" aria-label="Sections">
          <a href="#crew">Crew</a>
          <a href="#groups">Groups</a>
          <a href="#watching">Watching</a>
          <a href="#faq">FAQ</a>
        </nav>
        <a href={APP_STORE_URL} target="_blank" rel="noopener" className="dw-top-badge">
          <img src="/landing/assets/app-store-badge.svg" alt="Download on the App Store" />
        </a>
      </header>

      <section id="top" className="dw-promise" aria-labelledby="dw-promise-title">
        <div className="dw-promise-text">
          <h1 id="dw-promise-title">Share where you are. Only with the people you choose.</h1>
          <p>Your crew see you by name. A group's organiser picks who sees who. Sharing always stops on its own.</p>
          <a href="#groups" className="dw-new">
            <span>New in 1.6</span> Groups, with rules you pick <Arrow size={18} />
          </a>
        </div>
        <StoreBadges />
      </section>

      <div className="dw-doors">
        <a href="#crew" className="dw-door dw-door-crew">
          <h2>You and your crew</h2>
          <p>Hold Go and the people you know see your dot by name. Send a link so family can watch from home.</p>
          <ul>
            <li>Add crew by code, QR code, or standing together</li>
            <li>Get an alert when someone in your crew starts tracking</li>
            <li>Share for 2 to 24 hours, then it stops</li>
          </ul>
          <span className="dw-door-go">How Go works · 3 steps <Chevrons /></span>
        </a>
        <a href="#groups" className="dw-door dw-door-group">
          <h2>Organising a group</h2>
          <p>Start a group for a club outing, a rogaine or a race. Share the invite code. You pick who sees who.</p>
          <ul>
            <li>Everyone by name, No names, or Organiser only</li>
            <li>People join nearby, or with a six-letter code</li>
            <li>A group lasts from 3 hours to 10 days</li>
          </ul>
          <span className="dw-door-go">How groups work · 4 steps <Chevrons /></span>
        </a>
      </div>

      <p id="watching" className="dw-watch">
        <strong>Watching from home?</strong> Open the link you were sent in any browser. No app, no account.
        <a href={DEMO_WATCH_URL} className="dw-demo">Watch the demo dot <Arrow size={18} /></a>
      </p>

      <section id="crew" className="dw-half" aria-labelledby="dw-crew-title">
        <h2 id="dw-crew-title" className="dw-half-title">You and your crew</h2>
        <div className="dw-half-body">
          <div>
          <ol className="dw-steps">
            <Step n={1} title="Hold Go">
              Hold it, don't tap it, so a phone in a pocket can't start sharing.
            </Step>
            <Step n={2} title="Check who can see you">
              Your crew, on or off. People nearby, as a grey dot with no name, only if you turn it on. You can hide where you
              started. Then pick how long to share.
            </Step>
            <Step n={3} title="You're on the map">
              Your crew see you by name while you're both tracking. Send a watch link to anyone else. Hold Stop when you're
              done, or sharing stops on its own.
            </Step>
          </ol>
          <div className="dw-crew-add">
            <h3>Adding your crew</h3>
            <p>
              Crew are the people you know well. Add them with their code or QR code, or use Find new crew when you're
              standing next to each other. You see each other on the map whenever you're both tracking, and you can get an
              alert when one of them starts.
            </p>
          </div>
          </div>
          <div className="dw-shots">
            <Shot src="/landing/assets/app-start-1-6.png" alt="The DotWatcher start screen: your crew, the navy Go sign with Hold to start, and Join and Create" />
            <figure className="dw-shot dw-shot-video">
              <video src="/landing/uploads/dw-sending-demo.mp4" autoPlay loop muted playsInline preload="metadata" aria-label="A phone showing a live dot on the DotWatcher web map" />
              <figcaption>What someone with your watch link sees.</figcaption>
            </figure>
          </div>
        </div>
      </section>

      <section id="groups" className="dw-half dw-half-group" aria-labelledby="dw-groups-title">
        <h2 id="dw-groups-title" className="dw-half-title">Organising a group</h2>
        <div className="dw-half-body">
        <ol className="dw-steps">
          <Step n={1} title="Start a group">
            Give it any name and choose how long it lasts, from 3 hours to 10 days. You can have one group at a time.
          </Step>
          <Step n={2} title="Share the invite code">
            People join with the six-letter code. You can also turn on a join area on the map, so anyone standing inside it
            can join, with an entry code if you want one. You get a notification when someone joins.
          </Step>
          <Step n={3} title="Pick who sees who">
            You choose the rule below. Once the group starts, you can only make it stricter.
          </Step>
          <Step n={4} title="Nobody shows until they hold Go">
            Joining a group never starts tracking. Members appear on the map only after they hold Go, and they can leave at
            any time.
          </Step>
        </ol>
          <div className="dw-shots">
            <Shot src="/landing/assets/app-group-created-1-6.png" alt="Group created: the group's six-letter invite code, a Share invite button, and the line Nobody sees you until you press Go" />
            <Shot src="/landing/assets/app-join-no-names-1-6.png" alt="A nearby group under No names: Everyone in this group sees your dot, but not who you are. The organiser and your crew see who you are." caption="What someone joining a No names group is told." height={1197} />
          </div>
        </div>


        <div className="dw-rules" role="list">
          <Rule title="Everyone" dots={['name', 'name', 'name']}>
            Everyone in the group sees each other by name.
          </Rule>
          <Rule title="No names" dots={['grey', 'grey', 'grey']}>
            Members see each other as dots with no names. You see everyone by name, and they see you by name.
          </Rule>
          <Rule title="Organiser only" dots={['none', 'none', 'none']}>
            Only you see the members on the map. They don't see each other, or you.
          </Rule>
        </div>
      </section>

      <section className="dw-also" aria-labelledby="dw-also-title">
        <h2 id="dw-also-title" className="dw-half-title">Also in the app</h2>
        <dl>
          <div>
            <dt>Satellite tracking</dt>
            <dd>
              No cell signal? On a supported iPhone and carrier, your position keeps coming through over satellite, less
              often to save battery. Your dot shows a satellite mark while it does. It needs a clear view of the sky.
            </dd>
          </div>
          <div>
            <dt>Block or report</dt>
            <dd>Tap anyone's dot on the map to block or report them.</dd>
          </div>
          <div>
            <dt>Battery for watchers</dt>
            <dd>People watching your link can see how much battery your phone has left.</dd>
          </div>
        </dl>
      </section>

      <section id="faq" className="dw-faq" aria-labelledby="dw-faq-title">
        <h2 id="dw-faq-title" className="dw-half-title">Questions</h2>
        <dl>
          <Faq q="Is it only for iPhone?">
            You can use an iPhone today, and the Android app is in closed beta. Watchers can use any browser, no app needed.
          </Faq>
          <Faq q="Can I track without a group?">
            Yes. Hold Go on the start screen. Your crew can see you, and you can send a watch link to anyone else.
          </Faq>
          <Faq q="Who can see where I am?">
            Your crew, and the people in groups you've joined, see you by name while you're tracking, unless the group's
            organiser chose No names or Organiser only. Anyone you send a watch link to can follow you on the web. People
            nearby see you as a dot with no name, only if you turn that on. You can stop sharing at any time.
          </Faq>
          <Faq q="How accurate is the location?">
            It uses your phone's GPS, updated every 15 seconds. Like any GPS app, accuracy can vary with weather, buildings,
            or signal.
          </Faq>
          <Faq q="How many people can join a group?">
            DotWatcher handles small groups comfortably today: a club outing or a race-day crew.
          </Faq>
          <Faq q="Who is it for?">
            It started on the trails, and it works for any group that's on the move: club outings, trail and mountain trips,
            rogaine and orienteering, car clubs on a road trip, yacht racing, or anyone far from home whose family wants to
            know where they are.
          </Faq>
          <Faq q="Is it free?">Yes, free to use.</Faq>
        </dl>
      </section>

      <section className="dw-close" aria-label="Get the app">
        <p>Free on iPhone. Android is in closed beta.</p>
        <StoreBadges />
      </section>

      <footer className="dw-foot">
        <span>© 2026 Sean Kelly</span>
        <span className="dw-foot-links">
          <a href="/support">Support</a>
          <a href="/privacy">Privacy</a>
          <a href="/terms">Terms</a>
        </span>
        <a href="mailto:dotwatchr@skelstar.io">dotwatchr@skelstar.io</a>
      </footer>
    </main>
  )
}

function StoreBadges() {
  return (
    <div className="dw-stores">
      <a href={APP_STORE_URL} target="_blank" rel="noopener" className="dw-appstore">
        <img src="/landing/assets/app-store-badge.svg" alt="Download on the App Store" />
      </a>
      {/* Android is in closed beta: shown greyed out and not clickable. */}
      <div className="dw-play" aria-disabled="true">
        <span className="dw-play-box">
          <img src="/landing/assets/google-play-badge.png" alt="Get it on Google Play (closed beta)" />
        </span>
        <span className="dw-play-label">Android: closed beta</span>
      </div>
    </div>
  )
}

function Arrow({ size = 26 }: { size?: number }) {
  return (
    <svg className="dw-arrow" width={size} height={size} viewBox="0 0 24 24" aria-hidden="true">
      <path d="M3 12h16M13 5l7 7-7 7" fill="none" stroke="currentColor" strokeWidth="2.6" strokeLinecap="square" />
    </svg>
  )
}

// The app's Go chevrons (LandingSigns.swift, SignIcon.chevrons): two strokes in a 40 x 56 box, nudging right.
function Chevrons() {
  const s = 3.25
  return (
    <svg className="dw-chevrons" width="19" height="26" viewBox="0 0 40 56" aria-hidden="true">
      <path d={`M${s} ${s}L${s + 15} 28L${s} ${56 - s}M${s + 18} ${s}L${s + 33} 28L${s + 18} ${56 - s}`}
        fill="none" stroke="currentColor" strokeWidth="6.5" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  )
}

// A numbered step.
function Step({ n, title, children }: { n: number; title: string; children: ReactNode }) {
  return (
    <li className="dw-step">
      <span className="dw-step-n" aria-hidden="true">{n}</span>
      <div>
        <h3>{title}</h3>
        <p>{children}</p>
      </div>
    </li>
  )
}

// A real app screenshot (from the iOS preview workflow's demo scenes) in a plain phone outline.
function Shot({ src, alt, caption, height = 1304 }: { src: string; alt: string; caption?: string; height?: number }) {
  return (
    <figure className="dw-shot">
      <img src={src} alt={alt} loading="lazy" width={600} height={height} />
      {caption && <figcaption>{caption}</figcaption>}
    </figure>
  )
}
type DotKind = 'name' | 'grey' | 'none'
const crewNames = ['Mia', 'Tom', 'Ana']
const crewColours = ['#16A34A', '#DC2626', '#9333EA']

function Rule({ title, dots, children }: { title: string; dots: DotKind[]; children: ReactNode }) {
  return (
    <div className="dw-rule" role="listitem">
      <svg viewBox="0 0 220 90" className="dw-rule-map" aria-hidden="true">
        <rect width="220" height="90" fill="#E8EFDF" />
        <ellipse cx="110" cy="45" rx="96" ry="38" fill="rgba(250,204,21,.28)" stroke="#D4A72C" strokeWidth="1.25" />
        {dots.map((d, i) => {
          const x = 46 + i * 64
          const y = i === 1 ? 34 : 52
          if (d === 'none') return null
          return (
            <g key={i}>
              <circle cx={x} cy={y} r="9" fill={d === 'name' ? crewColours[i] : '#9EA3A8'} stroke="#fff" strokeWidth="3" />
              {d === 'grey' && <text x={x} y={y + 4} textAnchor="middle" fontSize="11" fontWeight="700" fill="#fff">?</text>}
              {d === 'name' && <text x={x + 13} y={y + 4} fontSize="12" fontWeight="700" fill="#1F3350">{crewNames[i]}</text>}
            </g>
          )
        })}
        {dots[0] === 'none' && <text x="110" y="50" textAnchor="middle" fontSize="12" fontWeight="700" fill="#6B5A12">Members hidden</text>}
      </svg>
      <h3>{title}</h3>
      <p>{children}</p>
    </div>
  )
}

function Faq({ q, children }: { q: string; children: ReactNode }) {
  return (
    <div className="dw-faq-row">
      <dt>{q}</dt>
      <dd>{children}</dd>
    </div>
  )
}

const css = `
@font-face { font-family: "Space Mono"; font-weight: 400; font-display: swap; src: url("/landing/fonts/space-mono-400-latin.woff2") format("woff2"); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: "Space Mono"; font-weight: 400; font-display: swap; src: url("/landing/fonts/space-mono-400-latin-ext.woff2") format("woff2"); unicode-range: U+0100-02BA, U+1E00-1EFF, U+2C60-2C7F, U+A720-A7FF; }
@font-face { font-family: "Space Mono"; font-weight: 700; font-display: swap; src: url("/landing/fonts/space-mono-700-latin.woff2") format("woff2"); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: "Space Mono"; font-weight: 700; font-display: swap; src: url("/landing/fonts/space-mono-700-latin-ext.woff2") format("woff2"); unicode-range: U+0100-02BA, U+1E00-1EFF, U+2C60-2C7F, U+A720-A7FF; }
@font-face { font-family: "Red Hat Text"; font-weight: 300 700; font-display: swap; src: url("/landing/fonts/red-hat-text-latin.woff2") format("woff2"); unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+2000-206F, U+20AC, U+2122, U+2212; }
@font-face { font-family: "Red Hat Text"; font-weight: 300 700; font-display: swap; src: url("/landing/fonts/red-hat-text-latin-ext.woff2") format("woff2"); unicode-range: U+0100-02BA, U+1E00-1EFF, U+2C60-2C7F, U+A720-A7FF; }

.dw {
  --navy: #1F3350; --orange: #F28C28; --cream: #F6F1E4; --sand: #F2EFE4; --ink: #1F2A3D; --red: #D0282F;
  --muted: #4A5568; --rule: rgba(31, 51, 80, .18);
  --mono: "Space Mono", ui-monospace, Menlo, monospace;
  --text: "Red Hat Text", system-ui, sans-serif;
  height: 100%; overflow-y: auto; -webkit-overflow-scrolling: touch; scroll-behavior: smooth;
  background: var(--cream); color: var(--navy); font-family: var(--text); font-size: 17px; line-height: 1.5;
  --edge: clamp(20px, 4.5vw, 64px);
}
.dw ::selection { background: var(--orange); color: var(--ink); }
.dw a { color: inherit; }
.dw :focus-visible { outline: 3px solid var(--orange); outline-offset: 3px; }
.dw h1, .dw h2, .dw h3, .dw p, .dw ul, .dw ol, .dw dl, .dw dd, .dw figure { margin: 0; }
.dw section[id], .dw [id="watching"] { scroll-margin-top: 16px; }

.dw-top { max-width: 1340px; margin: 0 auto; display: flex; align-items: center; gap: 24px; padding: 20px var(--edge); }
.dw-mark { display: flex; align-items: center; gap: 12px; font: 700 21px/1 var(--mono); text-decoration: none; letter-spacing: -.5px; }
.dw-mark img { width: 38px; height: 38px; border-radius: 9px; }
.dw-links { display: flex; gap: 28px; margin-left: auto; font-weight: 500; font-size: 16px; }
.dw-links a { text-decoration: none; padding: 6px 0; border-bottom: 2px solid transparent; }
.dw-links a:hover { border-bottom-color: var(--orange); }
.dw-top-badge img { height: 40px; display: block; }

.dw-promise, .dw-doors, .dw-watch, .dw-half, .dw-also, .dw-faq, .dw-close, .dw-foot { max-width: 1340px; margin-left: auto; margin-right: auto; }
.dw-promise { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); background: var(--navy); color: var(--sand); position: relative;
  display: grid; grid-template-columns: 1fr auto; align-items: end; gap: 40px; padding: 60px 56px 48px; }
.dw-promise::before { content: ""; position: absolute; inset: 0 0 auto 0; height: 14px; background: var(--orange); transform-origin: left; animation: dw-band .9s cubic-bezier(.16, 1, .3, 1) both; }
@keyframes dw-band { from { transform: scaleX(0); } to { transform: scaleX(1); } }
.dw-promise h1 { font: 700 clamp(34px, 3.9vw, 56px)/1.06 var(--mono); letter-spacing: -.03em; max-width: 28ch; text-wrap: balance; }
.dw-promise p { font-size: clamp(18px, 1.6vw, 21px); margin-top: 22px; max-width: 46ch; color: #E4E0D2; }
.dw-new { display: inline-flex; align-items: center; gap: 10px; margin-top: 26px; font-weight: 700; text-decoration: none; color: var(--sand); }
.dw-new span { white-space: nowrap; font: 700 13px/1 var(--mono); background: var(--orange); color: var(--ink); padding: 6px 8px; }
.dw-new:hover .dw-arrow { transform: translateX(4px); }

.dw-stores { display: flex; flex-direction: column; align-items: flex-end; gap: 12px; }
.dw-appstore img { height: 52px; display: block; }
.dw-play { display: flex; flex-direction: column; align-items: flex-end; gap: 6px; cursor: not-allowed; user-select: none; }
.dw-play-box { display: block; height: 52px; width: 175px; overflow: hidden; filter: grayscale(1); opacity: .45; }
.dw-play-box img { display: block; height: 77px; margin: -12.4px 0 0 -12.4px; pointer-events: none; }
.dw-play-label { font: 700 12px/1 var(--mono); letter-spacing: .04em; text-transform: uppercase; opacity: .75; }

.dw-doors { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); display: grid; grid-template-columns: 1fr 1fr; gap: 24px; margin-top: 24px; }
.dw-door { display: flex; flex-direction: column; gap: 14px; padding: 36px 40px 30px; text-decoration: none; transition: background-color .2s ease; }
.dw-door h2 { font: 700 clamp(28px, 2.8vw, 40px)/1.05 var(--mono); letter-spacing: -.02em; }
.dw-door p { font-size: 18px; max-width: 44ch; }
.dw-door ul { list-style: none; padding: 0; display: grid; gap: 8px; margin-top: 4px; font-size: 16px; }
.dw-door li { padding-left: 22px; position: relative; }
.dw-door li::before { content: ""; position: absolute; left: 2px; top: .55em; width: 9px; height: 9px; border-radius: 50%; background: currentColor; }
.dw-door-go { margin-top: auto; padding-top: 18px; display: flex; justify-content: space-between; align-items: center; font: 700 16px/1 var(--mono); border-top: 2px solid currentColor; }
.dw-arrow { flex: none; transition: transform .25s cubic-bezier(.16, 1, .3, 1); }
/* As ArrowNudge in the app: two quick 7px pushes right, then a rest, every 3.5 s. */
.dw-chevrons { flex: none; animation: dw-nudge 3.5s ease-in-out infinite; }
@keyframes dw-nudge { 0%, 12%, 24%, 100% { transform: translateX(0); } 6%, 18% { transform: translateX(7px); } }
.dw-door-crew { background: var(--cream); border: 4px solid var(--navy); }
.dw-door-crew:hover { background: #EFE8D6; }
.dw-door-group { background: var(--orange); color: var(--ink); border: 4px solid var(--orange); }
.dw-door-group:hover { background: #F49A3E; }

.dw .dw-watch { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); margin: 20px auto 0; padding: 16px 0; border-top: 1px solid var(--rule); border-bottom: 1px solid var(--rule); font-size: 17px; }
.dw-watch strong { font-family: var(--mono); margin-right: 6px; }
.dw-demo { display: inline-flex; align-items: center; gap: 8px; margin-left: 14px; font-weight: 700; text-decoration: underline; text-decoration-color: var(--orange); text-decoration-thickness: 2px; text-underline-offset: 4px; white-space: nowrap; }
.dw-demo:hover .dw-arrow { transform: translateX(4px); }

.dw-half, .dw-also, .dw-faq { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); margin-top: 112px; }
.dw-half-title { font: 700 clamp(30px, 3.4vw, 46px)/1.05 var(--mono); letter-spacing: -.02em; padding-bottom: 16px; border-bottom: 1px solid var(--rule); margin-bottom: 44px; }
.dw-half-body { display: grid; grid-template-columns: 1fr auto; gap: 64px; align-items: start; }
.dw-shots { display: flex; gap: 24px; align-items: flex-start; }
.dw-steps { list-style: none; padding: 0; display: grid; gap: 36px; }
.dw-step { display: grid; grid-template-columns: 52px 1fr; gap: 12px; align-items: start; }
.dw-step h3 { font-size: 21px; font-weight: 700; margin-bottom: 6px; }
.dw-step-n { font: 700 32px/.9 var(--mono); color: #B35A00; }
.dw-shot { width: 220px; }
.dw-shot img, .dw-shot video { display: block; width: 100%; height: auto; border: 5px solid var(--navy); border-radius: 30px; background: var(--navy); }
.dw-shot figcaption { margin-top: 10px; font-size: 14px; color: var(--muted); }
.dw-step p { color: var(--muted); max-width: 52ch; }



.dw-crew-add { margin-top: 44px; padding-left: 64px; }
.dw-crew-add h3 { font-size: 21px; margin-bottom: 6px; }
.dw-crew-add p { color: var(--muted); max-width: 52ch; }
/* The clip carries its own phone frame, so it gets no outline of ours. */
.dw-shot-video video { border: 0; border-radius: 0; background: none; }

.dw-rules { display: grid; grid-template-columns: repeat(3, 1fr); gap: clamp(20px, 3.4vw, 48px); margin-top: 72px; }
.dw-rule { min-width: 0; }
.dw-rule-map { display: block; width: 100%; height: auto; margin-bottom: 18px; }
.dw-rule-map text { font-family: var(--text); }
.dw-rule h3 { font: 700 22px/1.1 var(--mono); margin-bottom: 8px; }
.dw-rule p { color: var(--muted); font-size: 16px; }

.dw-also dl, .dw-faq dl { display: grid; }
.dw-also dl > div, .dw-faq-row { display: grid; grid-template-columns: minmax(200px, 1fr) 2fr; gap: 32px; padding: 22px 0; border-bottom: 1px solid var(--rule); }
.dw-also dl > div:first-child, .dw-faq-row:first-child { padding-top: 0; }
.dw-also dt, .dw-faq dt { font-weight: 700; font-size: 19px; }
.dw-also dd, .dw-faq dd { color: var(--muted); max-width: 66ch; }

.dw-close { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); margin-top: 112px; background: var(--navy); color: var(--sand); border-top: 14px solid var(--orange);
  display: flex; justify-content: space-between; align-items: center; gap: 32px; padding: 44px 56px; flex-wrap: wrap; }
.dw-close p { font: 700 clamp(24px, 2.6vw, 34px)/1.15 var(--mono); letter-spacing: -.02em; max-width: 26ch; text-wrap: balance; }

.dw-foot { box-sizing: border-box; width: calc(100% - 2 * var(--edge)); display: flex; justify-content: space-between; flex-wrap: wrap; gap: 12px; padding: 28px 0 40px; font-size: 14px; color: var(--muted); }
.dw-foot a { text-decoration: none; }
.dw-foot a:hover { text-decoration: underline; text-underline-offset: 3px; }
.dw-foot-links { display: flex; gap: 18px; }

@media (max-width: 1100px) {
  /* The phones move under the steps, lined up with the step text, so the steps keep their width. */
  .dw-half-body { grid-template-columns: 1fr; gap: 40px; }
  .dw-shots { padding-left: 64px; }
}
@media (max-width: 860px) {
  .dw-links { display: none; }
  .dw-top-badge { margin-left: auto; }
  .dw-promise { grid-template-columns: 1fr; padding: 48px 28px 32px; gap: 28px; }
  .dw-stores { align-items: flex-start; flex-direction: row; flex-wrap: wrap; }
  .dw-play { align-items: flex-start; }
  .dw-doors { grid-template-columns: 1fr; gap: 16px; }
  .dw-door { padding: 28px 24px 24px; }
  .dw-shot { width: min(220px, calc(50% - 8px)); }
  .dw-shots { gap: 16px; }
  .dw-half, .dw-also, .dw-faq, .dw-close { margin-top: 80px; }
  .dw-close { padding: 32px 28px; }
}
@media (max-width: 640px) {
  .dw-step { grid-template-columns: 40px 1fr; gap: 8px; }
  .dw-crew-add, .dw-shots { padding-left: 0; }
  .dw-demo { display: flex; width: fit-content; margin: 10px 0 0; }
  .dw-rules { grid-template-columns: 1fr; gap: 36px; }
  .dw-rule-map { max-width: 320px; }
  .dw-also dl > div, .dw-faq-row { grid-template-columns: 1fr; gap: 6px; }
}
@media (prefers-reduced-motion: reduce) {
  .dw { scroll-behavior: auto; }
  .dw-promise::before { animation: none; }
  .dw-arrow, .dw-door { transition: none; }
  .dw-chevrons { animation: none; }
}
`