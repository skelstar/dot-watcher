export type LegalPageKind = 'privacy' | 'terms' | 'support'

interface Props {
  kind: LegalPageKind
}

const lastUpdated = '30 Dec 2026'
const contactEmail = 'dotwatchr@skelstar.io'

export default function LegalPage({ kind }: Props) {
  const page = { privacy: privacyPage, terms: termsPage, support: supportPage }[kind]

  return (
    <main style={pageShell}>
      <nav style={topNav}>
        <a href="/" style={brandLink}>Dot Watcher</a>
        <span style={navLinks}>
          <a href="/privacy" style={navLink}>Privacy</a>
          <a href="/terms" style={navLink}>Terms</a>
          <a href="/support" style={navLink}>Support</a>
        </span>
      </nav>
      <article style={content}>
        {kind !== 'support' && <p style={eyebrow}>Last updated {lastUpdated}</p>}
        <h1 style={title}>{page.title}</h1>
        {page.sections.map(section => (
          <section key={section.heading} style={sectionBlock}>
            <h2 style={heading}>{section.heading}</h2>
            {section.paragraphs.map(paragraph => (
              <p key={paragraph} style={paragraphStyle}>{paragraph}</p>
            ))}
          </section>
        ))}
      </article>
    </main>
  )
}

const privacyPage = {
  title: 'Privacy Policy',
  sections: [
    {
      heading: 'Overview',
      paragraphs: [
        'Dot Watcher helps people share live location during a run, race, or similar group activity. The service is under active development and may change as we learn from early use.',
        'This policy explains what data Dot Watcher collects, why it is collected, and how it is used. It is intended to be clear about precise location data because that is the core purpose of the app.',
      ],
    },
    {
      heading: 'Data We Collect',
      paragraphs: [
        'Account data: email address or username, display name (including the name your crew sees), password hash, access token metadata, logout revocation records, and timestamps related to account activity.',
        'Group and session data: invite codes, membership records, which groups and sessions you created, the name you use in each one, and, if you let people nearby join a group you created, its join location.',
        'Crew and visibility data: who is in your crew, people you have blocked, and your "Who can see me" choices for runs started with Go.',
        'Location data: precise latitude and longitude, heading when available, GPS capture timestamp, and the group, session, or run it belongs to.',
        'Device status sent with each location update: battery level (iOS, when available), whether the phone is on a very limited connection such as satellite, and when the app expects to send its next update.',
        "Device details sent with requests: your device's name (for example \"Sam's iPhone\"), an ID the app makes for your device, and the app version.",
        'Activity records: what you did in the app and when, for example starting or stopping a run or joining a group, with your device ID and app version.',
        'Routes: GPX route files you choose to add to a session or a run.',
        'Operational data: server logs may include invite codes, display names, device names and IDs, request outcomes, and precise location details needed to debug tracking problems.',
      ],
    },
    {
      heading: 'How We Use Data',
      paragraphs: [
        'We use account and membership data to authenticate users and decide who can see whose location.',
        'We use location data to show live positions to the people allowed to see you, and to find groups and runs near you that you can join.',
        'We use device status to show the people who can see you how much battery your phone has left, and to tell a slow but working connection apart from one that has stopped.',
        'We use routes to draw the planned course on the map for the people who can see your session or run.',
        'We use device details, activity records, and operational data to diagnose bugs, investigate abuse and reports, improve reliability, and understand whether the service is working as expected.',
      ],
    },
    {
      heading: 'Sharing and Visibility',
      paragraphs: [
        'Nobody sees your location until you press Go (or start tracking in a session). Joining a group does not start tracking.',
        'Your crew: by default your crew sees you by name, wherever you are, while you are out. You can turn this off in "Who can see me". While you are in an "Organiser only" group, your crew does not see you.',
        'Groups: what the other members of a group see depends on the rule its organiser chose, which the app shows you before you join. "Everyone": every member sees you by name, wherever you are, while you are out. "No names": every member sees your dot but not your name; the organiser and your crew still see your name. "Organiser only": only the organiser sees you, and nobody else does, not even your crew or people nearby. An organiser can make a group\'s rule stricter later, but never looser. Leaving the group stops this. Anyone with a group\'s invite code can join it, and a group that its creator has opened to people nearby can be joined by anyone close to its join location, so the members may be people you do not know.',
        'People outside your crew and groups: they cannot see you unless you allow it. If you do, they see you only as an anonymous dot, only while they are out themselves and within 5 km of you, and by default not until you are 300 m from where your run began. You can turn off every setting so that nobody sees you.',
        'Watching on the web: anyone with a group\'s or session\'s invite code can watch, on the web and without an account, the live positions of members who are tracking in that session (not people out on Go), and can turn on a trail showing each person\'s last 30 minutes. They cannot see anything after the group or session has ended. Anyone who has a watch link you made can see you on the web, without an account. A link for one run works until that run ends. A link for a trip works for the time you choose, up to 14 days, and shows every run you make with Go in that time, but no location between runs, only when you were last heard from if a run ended because your phone lost contact. You can turn off all your links at any time.',
        '"Find new crew": while you have it on, people within about 50 m who also have it on can see that you are nearby, by name, so you can add each other as crew.',
        'Groups near you: to show you groups and runs you can join, the app sends your location to the server. If you let people nearby join a group you created, its join location is shown on the map to people near it.',
        'Battery level is visible to the same people who can see your location. A route added to a session can be downloaded by anyone with that session\'s invite code. A route added to a run started with Go is visible to you, your crew, your groups, and anyone with a watch link, and is deleted when the run ends.',
        'Dot Watcher administrators can see and replay stored positions, to investigate problems and reports.',
        'You can block another user. Blocking removes them from any group or session you share, ends any crew link with them, prevents them from joining groups and sessions you create, and stops your location and theirs from being visible to each other. You can also report someone to us by email from the map.',
        'We do not sell location data. We may disclose data if required by law or if necessary to protect users, the service, or others.',
      ],
    },
    {
      heading: 'Retention and Deletion',
      paragraphs: [
        'Positions from runs started with Go are deleted 7 days after the run. Positions from groups and sessions are deleted 7 days after the group or session ends, and the group itself soon after. Activity records are deleted after 30 days.',
        'Live in-memory location state may be cleared when the server restarts or when an admin clears a session.',
        'You can delete your account from Account in the app, or at https://dot-watcher.skelstar.io/delete-account. Account deletion removes your account, memberships, groups and sessions you created, activity records, and stored location rows linked to your account. Other active tokens for the deleted account stop working after deletion.',
        `Historical records without account attribution, admin-uploaded recordings, or operational logs may not be linked to your account. For deletion help with those records, contact ${contactEmail} with enough detail to identify the account or session.`,
      ],
    },
    {
      heading: 'Your Choices',
      paragraphs: [
        'Before your location is first shared with the other members of a session, the app asks you to confirm. If you decline, you leave the session.',
        'You can stop sharing location at any time by pressing Stop in the app, signing out, or turning off location permission in your phone\'s settings. Sharing also stops automatically after 24 hours if not stopped sooner.',
        'You can change "Who can see me" before or during a run, leave a group at any time, and block or report another user. See "Sharing and Visibility" above for what each does.',
        'You should only join, create, or share groups and sessions with people who understand that precise location data will be visible to their members.',
      ],
    },
    {
      heading: 'Contact',
      paragraphs: [
        `Questions or privacy requests can be sent to ${contactEmail}.`,
      ],
    },
  ],
}

// The App Store Support URL points here, so the contact email comes first.
const supportPage = {
  title: 'Support',
  sections: [
    {
      heading: 'Contact',
      paragraphs: [
        `Email ${contactEmail} with questions, problems, or feedback about Dot Watcher. Include your display name and, if it is about a group, session or run, roughly when it happened, so we can find it.`,
      ],
    },
    {
      heading: 'Why does Dot Watcher need background location?',
      paragraphs: [
        'Your phone is usually locked in a pocket while you run, so the app needs location access in the background to keep your dot moving for the people watching. It only tracks you after you press Go (or start tracking in a session), and it stops when you stop.',
      ],
    },
    {
      heading: 'Who can see me?',
      paragraphs: [
        'While you are out, your crew and everyone in your groups see you by name, unless a group\'s organiser chose a stricter rule: in a "No names" group, members see your dot but not your name, and in an "Organiser only" group, only the organiser sees you. Nobody else sees you unless you allow it. Tap "Who can see me" before or during a run to change this. You can also send someone a link to watch your run on the web. The Privacy Policy has the full details.',
      ],
    },
    {
      heading: 'How do I leave a group?',
      paragraphs: [
        'Open the group from its sign on the start screen, or from Your groups on the Go map, and choose Leave group. Its members stop seeing you straight away.',
      ],
    },
    {
      heading: 'How do I block or report someone?',
      paragraphs: [
        'On the map, touch and hold their dot, or find them in the list of people (on iPhone, touch and hold their name). Choose Block or Report.',
        'Blocked people cannot see your location, join groups or sessions you create, or appear in groups or sessions you are both in. Blocking also removes them from your crew. You can unblock people in Account > Blocked users.',
        `Report opens an email to ${contactEmail} with their name filled in. Tell us what happened. You can also write to us directly.`,
      ],
    },
    {
      heading: 'How do I delete my account?',
      paragraphs: [
        'In the app, go to Account > Delete account. On any device, you can also delete it at dot-watcher.skelstar.io/delete-account. Deleting your account removes your account, your memberships, the groups and sessions you created, and the location data linked to your account.',
      ],
    },
  ],
}

const termsPage = {
  title: 'Terms of Use',
  sections: [
    {
      heading: 'Service Availability',
      paragraphs: [
        'Dot Watcher is under active development. Features may change, and the service may occasionally be unavailable or affected by bugs. Use the service at your own risk.',
        'The app is not intended for emergency response, rescue, medical, safety-critical tracking, or any situation where delayed, inaccurate, or missing location data could cause harm.',
      ],
    },
    {
      heading: 'Location Accuracy and Availability',
      paragraphs: [
        'Location data can be delayed, inaccurate, incomplete, or unavailable because of GPS limitations, device settings, battery state, network coverage, server issues, or app bugs.',
        'You are responsible for using appropriate backup safety plans for races, runs, events, and travel. Do not rely on Dot Watcher as your only way to locate someone.',
      ],
    },
    {
      heading: 'Accounts and Sessions',
      paragraphs: [
        'You are responsible for your account, password, session invitations, and the people you invite into a session.',
        'Only create, join, share, or track in sessions where everyone involved has consented to the intended location sharing.',
        "Anyone with a session's invite code can join it and choose to join as a runner, without owner approval — only share invite codes with people you want tracking in your session.",
      ],
    },
    {
      heading: 'Acceptable Use',
      paragraphs: [
        'Do not use Dot Watcher to track people without consent, harass others, scrape data, attack the service, or interfere with other users.',
        'Do not share invite links publicly unless you accept that anyone with the link may be able to request membership in the session.',
      ],
    },
    {
      heading: 'No Warranty',
      paragraphs: [
        'Dot Watcher is provided as is and as available, without warranties of any kind. We do not guarantee accuracy, uptime, data retention, or fitness for a particular purpose.',
        'To the maximum extent permitted by law, we are not liable for losses or damages arising from use of the service.',
      ],
    },
    {
      heading: 'Changes',
      paragraphs: [
        'We may update these terms as the service evolves. Continued use of Dot Watcher after an update means you accept the updated terms.',
        `Questions can be sent to ${contactEmail}.`,
      ],
    },
  ],
}

const pageShell: React.CSSProperties = {
  // A fixed height, not minHeight: html/body/#root don't scroll (the map needs that), so this box must.
  height: '100%',
  overflowY: 'auto',
  WebkitOverflowScrolling: 'touch',
  background: '#f6f8fa',
  color: '#24292f',
  fontFamily: 'system-ui, sans-serif',
}

const topNav: React.CSSProperties = {
  position: 'sticky',
  top: 0,
  zIndex: 1,
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'space-between',
  gap: 16,
  padding: '12px 18px',
  background: '#fff',
  boxShadow: '0 1px 0 rgba(0,0,0,0.08)',
}

const brandLink: React.CSSProperties = {
  color: '#24292f',
  textDecoration: 'none',
  fontWeight: 700,
}

const navLinks: React.CSSProperties = {
  display: 'flex',
  gap: 12,
}

const navLink: React.CSSProperties = {
  color: '#1f6feb',
  textDecoration: 'none',
  fontSize: '0.9rem',
}

const content: React.CSSProperties = {
  width: 'min(780px, 100%)',
  margin: '0 auto',
  padding: '32px 18px 56px',
}

const eyebrow: React.CSSProperties = {
  margin: '0 0 8px',
  color: '#57606a',
  fontSize: '0.85rem',
}

const title: React.CSSProperties = {
  margin: '0 0 24px',
  fontSize: '2rem',
}

const sectionBlock: React.CSSProperties = {
  marginBottom: 24,
}

const heading: React.CSSProperties = {
  margin: '0 0 8px',
  fontSize: '1.15rem',
}

const paragraphStyle: React.CSSProperties = {
  margin: '0 0 10px',
  lineHeight: 1.55,
}
