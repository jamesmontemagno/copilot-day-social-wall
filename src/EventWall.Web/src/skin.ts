import { useSyncExternalStore } from 'react'

export type Skin = 'classic' | 'copilotday'
export type EventTheme = 'community' | 'copilotday'

export const skinStorageKey = 'eventwall:skin'
export const eventThemeStorageKey = 'eventwall:eventTheme'
const defaultSkins: Record<EventTheme, Skin> = { community: 'classic', copilotday: 'copilotday' }
const communitySkins: { value: Skin; label: string }[] = [{ value: 'classic', label: 'Classic' }]
const copilotdaySkins: { value: Skin; label: string }[] = [
  { value: 'copilotday', label: 'GitHub Copilot' },
]
export const skinOptions = communitySkins

export function currentEventTheme(): EventTheme {
  const value = document.documentElement.dataset.eventTheme
  return value === 'copilotday' ? 'copilotday' : 'community'
}

export function skinOptionsForTheme(theme: EventTheme = currentEventTheme()) {
  return theme === 'copilotday' ? copilotdaySkins : communitySkins
}

function storageKeyForTheme(theme: EventTheme) {
  return theme === 'community' ? skinStorageKey : `${skinStorageKey}:${theme}`
}

const listeners = new Set<() => void>()

function isSkin(value: string | null, theme = currentEventTheme()): value is Skin {
  return skinOptionsForTheme(theme).some(option => option.value === value)
}

export function readSkin(): Skin {
  try {
    const saved = localStorage.getItem(storageKeyForTheme(currentEventTheme()))
    return isSkin(saved) ? saved : defaultSkins[currentEventTheme()]
  } catch (error) {
    console.warn('Could not read the saved wall style.', error)
    return defaultSkins[currentEventTheme()]
  }
}

function applySkin(skin: Skin) {
  if (currentEventTheme() === 'copilotday') {
    delete document.documentElement.dataset.skin
    document.documentElement.dataset.copilotSkin = skin
  } else {
    delete document.documentElement.dataset.copilotSkin
    if (skin === 'classic') delete document.documentElement.dataset.skin
    else document.documentElement.dataset.skin = skin
  }
}

export function currentSkin(): Skin {
  const theme = currentEventTheme()
  const value = theme === 'copilotday'
    ? document.documentElement.dataset.copilotSkin ?? null
    : document.documentElement.dataset.skin ?? null
  // Classic is represented by the absence of data-skin after initialization.
  return isSkin(value, theme) ? value : theme === 'copilotday' ? defaultSkins.copilotday : 'classic'
}

export function initializeSkin() {
  let theme: EventTheme = document.documentElement.dataset.eventTheme === 'copilotday' ? 'copilotday' : 'community'
  try {
    const savedTheme = localStorage.getItem(eventThemeStorageKey)
    if (!document.documentElement.dataset.eventTheme && (savedTheme === 'copilotday' || savedTheme === 'community')) theme = savedTheme
  } catch (error) {
    console.warn('Could not read the saved event theme.', error)
  }
  document.documentElement.dataset.eventTheme = theme
  applySkin(readSkin())
}

export function setEventTheme(theme: string | undefined) {
  const validTheme: EventTheme = theme === 'copilotday' ? 'copilotday' : 'community'
  document.documentElement.dataset.eventTheme = validTheme
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', validTheme === 'copilotday' ? '#101411' : '#101116')
  applySkin(readSkin())
  listeners.forEach(listener => listener())
  try {
    localStorage.setItem(eventThemeStorageKey, validTheme)
  } catch (error) {
    console.warn('Could not save the event theme.', error)
  }
}

/** Applies the skin immediately and returns false when the preference could not be saved. */
export function setSkin(skin: Skin): boolean {
  if (!isSkin(skin)) return false
  applySkin(skin)
  listeners.forEach(listener => listener())
  try {
    localStorage.setItem(storageKeyForTheme(currentEventTheme()), skin)
    return true
  } catch (error) {
    console.warn('Could not save the wall style.', error)
    return false
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

export function useSkin() {
  return useSyncExternalStore(subscribe, currentSkin)
}
