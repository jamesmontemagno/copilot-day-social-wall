import { copyFile, mkdir } from 'node:fs/promises'

// Keep Blazor publishing independent of npm while sharing the exact installed Primer release.
const source = new URL('../../src/EventWall.Web/node_modules/@primer/react-brand/', import.meta.url)
const target = new URL('../../src/EventWall.Web/public/copilotday/', import.meta.url)
await mkdir(target, { recursive: true })
await copyFile(new URL('lib/css/main.css', source), new URL('primer.css', target))
console.log('Synced the official Primer Brand stylesheet for React and Blazor.')
