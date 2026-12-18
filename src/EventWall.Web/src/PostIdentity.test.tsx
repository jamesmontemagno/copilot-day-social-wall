import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import PostIdentity, { ProfileName } from './PostIdentity'
import type { Post } from './shared'
import { setEventTheme } from './skin'

afterEach(() => {
  cleanup()
  localStorage.clear()
  delete document.documentElement.dataset.eventTheme
  delete document.documentElement.dataset.copilotSkin
  delete document.documentElement.dataset.skin
})
const post: Post = { id: 'one', source: 'Bluesky', authorName: 'Viewer', text: 'Hello', receivedAtUtc: '2026-10-26' }

it('always shows a recognizable service icon without needing an avatar', () => {
  render(<PostIdentity post={post} />)
  expect(screen.getByRole('img', { name: 'Bluesky' })).toBeTruthy()
  expect(screen.queryByAltText('Avatar of Viewer')).toBeNull()
})
it('shows supplied avatars without sending a referrer and falls back on load failure', () => {
  render(<PostIdentity post={{ ...post, authorAvatarUrl: 'https://cdn.bsky.app/avatar.jpg' }} />)
  const image = screen.getByAltText('Avatar of Viewer')
  expect(image.getAttribute('referrerpolicy')).toBe('no-referrer')
  fireEvent.error(image)
  expect(screen.queryByAltText('Avatar of Viewer')).toBeNull()
  expect(screen.getByRole('img', { name: 'Bluesky' })).toBeTruthy()
})
it('uses the neutral portal service icon for community questions', () => {
  const question: Post = { ...post, source: 'Portal', id: 'question-one', authorAvatarUrl: 'https://example.test/unused.png' }
  const { container, rerender } = render(<PostIdentity post={question} />)
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
  expect(container.querySelector('img')).toBeNull()
  rerender(<PostIdentity post={{ ...question, authorName: 'A renamed attendee', status: 'Live', version: 3 }} />)
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
})
it('uses the GitHub mark for Copilot Day questions across updates and remounts', () => {
  setEventTheme('copilotday')
  const question: Post = { ...post, source: 'Portal', id: 'question-one' }
  const { container, rerender, unmount } = render(<PostIdentity post={question} />)
  const icon = () => screen.getByRole('img', { name: 'GitHub Copilot Day question icon' })
  expect(icon().querySelector('svg')).toBeTruthy()
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
  expect(container.querySelector('img')).toBeNull()
  rerender(<PostIdentity post={{ ...question, authorName: 'Renamed', status: 'Live', version: 3 }} />)
  expect(icon()).toBeTruthy()
  rerender(<PostIdentity post={{ ...question, id: 'question-two' }} />)
  expect(icon()).toBeTruthy()
  unmount()
  render(<PostIdentity post={question} />)
  expect(icon()).toBeTruthy()
})
it('updates existing question identities when the event theme changes', () => {
  render(<PostIdentity post={{ ...post, source: 'Portal' }} />)
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
  act(() => { setEventTheme('copilotday') })
  expect(screen.getByRole('img', { name: 'GitHub Copilot Day question icon' })).toBeTruthy()
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
  act(() => { setEventTheme('community') })
  expect(screen.getByRole('img', { name: 'Event portal' })).toBeTruthy()
})
it('links the profile safely without turning a display name into an identity', () => {
  render(<ProfileName post={{ ...post, authorProfileUrl: 'https://bsky.app/profile/did:plc:test' }} />)
  expect(screen.getByRole('link', { name: 'Viewer' }).getAttribute('rel')).toBe('noopener noreferrer')
})
