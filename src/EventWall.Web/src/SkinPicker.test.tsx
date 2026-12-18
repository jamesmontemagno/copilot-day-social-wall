import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import SkinPicker from './SkinPicker'
import { initializeSkin, setEventTheme } from './skin'

afterEach(() => {
  cleanup()
  localStorage.clear()
  delete document.documentElement.dataset.eventTheme
  delete document.documentElement.dataset.copilotSkin
  delete document.documentElement.dataset.skin
})

it('uses the single Copilot Day style without a picker', () => {
  initializeSkin()
  setEventTheme('copilotday')
  expect(document.documentElement.dataset.copilotSkin).toBe('copilotday')
  render(<SkinPicker />)
  expect(screen.queryByRole('combobox', { name: 'Wall style' })).toBeNull()
})

it('ignores removed artwork and style preferences', () => {
  localStorage.setItem('eventwall:skin', 'removed-style')
  localStorage.setItem('eventwall:skin:copilotday', 'copilotday-vibrant')
  setEventTheme('copilotday')
  expect(document.documentElement.dataset.copilotSkin).toBe('copilotday')
  expect(document.documentElement.dataset.skin).toBeUndefined()
})
