// Copying text to the clipboard, for the "Copy" button beside a new password. No React in here, so it can be unit-tested
// under plain node: the browser's pieces are passed in.

export interface ClipboardLike {
  writeText(text: string): Promise<void>
}

// The old way, for a browser or page that won't give us the clipboard API (it needs https or localhost): select the text
// in a hidden box and ask the page to copy the selection. Returns whether it worked.
export function execCommandCopy(text: string, doc: Document = document): boolean {
  const box = doc.createElement('textarea')
  box.value = text
  box.setAttribute('readonly', '')
  box.style.position = 'fixed'
  box.style.opacity = '0'
  doc.body.appendChild(box)
  try {
    box.select()
    return doc.execCommand('copy')
  } catch {
    return false
  } finally {
    doc.body.removeChild(box)
  }
}

// True when the text was copied. Never throws: a refused copy (no permission, an insecure page) is just false.
export async function copyText(
  text: string,
  clipboard: ClipboardLike | undefined = globalThis.navigator?.clipboard,
  fallback: (text: string) => boolean = execCommandCopy,
): Promise<boolean> {
  if (clipboard) {
    try {
      await clipboard.writeText(text)
      return true
    } catch { /* try the old way */ }
  }
  try {
    return fallback(text)
  } catch {
    return false
  }
}
