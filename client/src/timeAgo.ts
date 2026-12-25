export function timeAgo(timestamp: string) {
  try {
    const mins = Math.floor((Date.now() - new Date(timestamp).getTime()) / 60000)
    if (mins < 1) return 'just now'
    if (mins === 1) return '1 min ago'
    if (mins < 60) return `${mins} mins ago`
    const hrs = Math.floor(mins / 60)
    if (hrs === 1) return '1 hr ago'
    if (hrs < 24) return `${hrs} hrs ago`
    return `${Math.floor(hrs / 24)}d ago`
  } catch { return timestamp }
}
