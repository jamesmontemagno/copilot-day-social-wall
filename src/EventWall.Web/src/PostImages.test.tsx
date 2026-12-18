import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import PostImages from './PostImages'
import type { Post } from './shared'

afterEach(cleanup)
const post: Post = { id: 'one', source: 'Bluesky', authorName: 'Viewer', text: 'Hello', receivedAtUtc: '2026-10-26' }
it('renders at most four attachments with alt text and no referrer', () => {
  render(<PostImages post={{ ...post, images: Array.from({ length: 6 }, (_, index) => ({ url: `https://cdn.bsky.app/${index}.jpg`, alt: `Photo ${index}` })) }} />)
  expect(screen.getAllByRole('img')).toHaveLength(4)
  expect(screen.getByAltText('Photo 0').getAttribute('referrerpolicy')).toBe('no-referrer')
  expect(screen.queryByRole('button')).toBeNull()
})
it('shows an explicit unavailable state for failed images and handles missing alt text', () => {
  render(<PostImages post={{ ...post, images: [{ url: '/demo-images/code.svg', alt: null }] }} expanded />)
  fireEvent.error(screen.getByAltText('Image attached to this post'))
  expect(screen.getByText('Image unavailable')).toBeTruthy()
})
it('does not render a gallery for posts without photos', () => {
  const { container } = render(<PostImages post={post} />)
  expect(container.childElementCount).toBe(0)
})
it('shows video posters with a badge on cards and a named preview button', () => {
  const onPreview = vi.fn()
  const video = { url: 'https://pbs.twimg.com/poster.jpg', alt: 'Launch teaser', videoUrl: 'https://video.twimg.com/clip.mp4', videoKind: 'mp4' as const }
  render(<PostImages post={{ ...post, images: [video] }} onPreview={onPreview} />)
  expect(screen.getByRole('group', { name: '1 attached video' })).toBeTruthy()
  expect(screen.getByAltText('Launch teaser').getAttribute('referrerpolicy')).toBe('no-referrer')
  expect(screen.getByText('Video')).toBeTruthy()
  expect(document.querySelector('video')).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'Preview video 1 of 1 by Viewer' }))
  expect(onPreview).toHaveBeenCalledExactlyOnceWith(video)
})
describe('expanded video playback', () => {
  const mp4 = { url: '/poster.jpg', alt: null, videoUrl: 'https://video.twimg.com/clip.mp4', videoKind: 'mp4' as const }
  let play: ReturnType<typeof vi.spyOn>
  beforeEach(() => {
    play = vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue(undefined)
    vi.spyOn(HTMLMediaElement.prototype, 'pause').mockImplementation(() => undefined)
    vi.spyOn(HTMLMediaElement.prototype, 'load').mockImplementation(() => undefined)
  })
  afterEach(() => { cleanup(); vi.restoreAllMocks(); vi.unstubAllGlobals() })

  it('autoplays muted with controls and stops when closed', () => {
    const { unmount } = render(<PostImages post={{ ...post, images: [mp4] }} expanded />)
    const element = screen.getByLabelText('Video attached to this post') as HTMLVideoElement
    expect(element.tagName).toBe('VIDEO')
    expect(element.muted).toBe(true)
    expect(element.controls).toBe(true)
    expect(element.getAttribute('src')).toBe(mp4.videoUrl)
    expect(element.getAttribute('poster')).toBe('/poster.jpg')
    expect(play).toHaveBeenCalledTimes(1)
    unmount()
    expect(element.getAttribute('src')).toBeNull()
  })

  it('does not autoplay when motion is reduced or playback is manual', () => {
    vi.stubGlobal('matchMedia', (query: string) => ({ matches: query.includes('reduce') }))
    render(<PostImages post={{ ...post, images: [mp4] }} expanded />)
    cleanup()
    vi.unstubAllGlobals()
    render(<PostImages post={{ ...post, images: [mp4] }} expanded autoPlay={false} />)
    expect(screen.getByLabelText('Video attached to this post')).toBeTruthy()
    expect(play).not.toHaveBeenCalled()
  })

  it('keeps the poster with an unavailable status when the video fails', () => {
    render(<PostImages post={{ ...post, images: [mp4] }} expanded />)
    fireEvent.error(screen.getByLabelText('Video attached to this post'))
    expect(screen.getByRole('status').textContent).toBe('Video unavailable')
    expect(screen.getByAltText('Video attached to this post').getAttribute('src')).toBe('/poster.jpg')
  })

  it.each([true, false])('streams Bluesky HLS through lazy-loaded hls.js, or natively without MSE (MSE: %s)', async mse => {
    const attachMedia = vi.fn()
    const loadSource = vi.fn()
    const destroy = vi.fn()
    vi.doMock('hls.js/light', () => ({
      default: Object.assign(function Hls() { return { on: vi.fn(), loadSource, attachMedia, destroy } },
        { isSupported: () => mse, Events: { ERROR: 'error', MANIFEST_PARSED: 'parsed' } })
    }))
    vi.spyOn(HTMLMediaElement.prototype, 'canPlayType').mockReturnValue('maybe')
    const stream = { url: 'https://video.bsky.app/watch/did/cid/thumbnail.jpg', alt: 'Demo', videoUrl: 'https://video.bsky.app/watch/did/cid/playlist.m3u8', videoKind: 'hls' as const }
    const { unmount } = render(<PostImages post={{ ...post, images: [stream] }} expanded />)
    const element = screen.getByLabelText('Demo')
    if (mse) {
      await waitFor(() => expect(loadSource).toHaveBeenCalledWith(stream.videoUrl))
      expect(attachMedia).toHaveBeenCalledWith(element)
      expect(element.getAttribute('src')).toBeNull()
    } else {
      await waitFor(() => expect(element.getAttribute('src')).toBe(stream.videoUrl))
      expect(loadSource).not.toHaveBeenCalled()
    }
    unmount()
    expect(destroy).toHaveBeenCalledTimes(mse ? 1 : 0)
    vi.doUnmock('hls.js/light')
  })
})
it('provides named preview buttons only when enabled and never opens a failed attachment', () => {
  const onPreview = vi.fn()
  const images = [{ url: '/one.jpg', alt: 'First photo' }, { url: '/two.jpg', alt: 'Second photo' }]
  render(<PostImages post={{ ...post, images }} onPreview={onPreview} />)
  const second = screen.getByRole('button', { name: 'Preview image 2 of 2 by Viewer' })
  expect(second.getAttribute('aria-haspopup')).toBe('dialog')
  expect(second.getAttribute('type')).toBe('button')
  fireEvent.click(second)
  expect(onPreview).toHaveBeenCalledExactlyOnceWith(images[1])
  fireEvent.error(screen.getByAltText('First photo'))
  expect(screen.queryByRole('button', { name: 'Preview image 1 of 2 by Viewer' })).toBeNull()
  expect(screen.getByText('Image unavailable')).toBeTruthy()
  expect(onPreview).toHaveBeenCalledTimes(1)
})
