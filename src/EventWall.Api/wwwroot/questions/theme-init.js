const root = document.documentElement
let theme = 'dark'
try {
  const saved = localStorage.getItem('eventwall:theme')
  if (saved === 'dark' || saved === 'light') theme = saved
} catch (error) {
  if (!(error instanceof DOMException)) throw error
  console.warn('Could not read the saved color theme.', error.name)
}
root.dataset.theme = theme
