import { useEffect, useRef, useState } from 'react'
import { PlayIcon } from '@primer/octicons-react'
import type { PostImage } from './shared'

const prefersReducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false
const videoLabel = (image: PostImage) => image.alt?.trim() || 'Video attached to this post'

export function VideoPoster({ image, onFail }: { image: PostImage; onFail: () => void }) {
  return <span className="post-video-poster">
    <img src={image.url} alt={videoLabel(image)} loading="lazy" referrerPolicy="no-referrer" onError={onFail} />
    <span className="post-video-badge"><PlayIcon size={16} aria-hidden="true" />Video</span>
  </span>
}

export function VideoPlayer({ image, autoPlay }: { image: PostImage; autoPlay: boolean }) {
  const video = useRef<HTMLVideoElement>(null)
  const [failed, setFailed] = useState(false)
  const [playOnLoad] = useState(() => autoPlay && !prefersReducedMotion())
  const { videoUrl, videoKind } = image

  useEffect(() => {
    const element = video.current
    if (!element || !videoUrl) return
    let disposed = false
    let hls: { destroy: () => void } | undefined
    setFailed(false)
    element.muted = true
    const play = () => { if (playOnLoad) void element.play()?.catch(() => undefined) }
    const playNatively = () => {
      element.src = videoUrl
      play()
    }
    // Prefer hls.js (Media Source Extensions); native HLS is the fallback for iOS, where MSE is unavailable.
    if (videoKind === 'hls') {
      import('hls.js/light').then(({ default: Hls }) => {
        if (disposed) return
        if (!Hls.isSupported()) {
          if (element.canPlayType('application/vnd.apple.mpegurl')) playNatively()
          else setFailed(true)
          return
        }
        const instance = new Hls({ capLevelToPlayerSize: true })
        hls = instance
        instance.on(Hls.Events.ERROR, (_event, data) => { if (data.fatal) setFailed(true) })
        instance.on(Hls.Events.MANIFEST_PARSED, play)
        instance.loadSource(videoUrl)
        instance.attachMedia(element)
      }).catch(() => {
        if (disposed) return
        if (element.canPlayType('application/vnd.apple.mpegurl')) playNatively()
        else setFailed(true)
      })
    } else {
      playNatively()
    }
    return () => {
      disposed = true
      hls?.destroy()
      element.pause()
      element.removeAttribute('src')
      element.load()
    }
  }, [videoUrl, videoKind, playOnLoad])

  if (failed) return <span className="post-video-unavailable">
    <img src={image.url} alt={videoLabel(image)} referrerPolicy="no-referrer" />
    <span role="status">Video unavailable</span>
  </span>
  return <video ref={video} className="post-video" poster={image.url} aria-label={videoLabel(image)}
    controls muted loop playsInline preload="metadata" onError={() => setFailed(true)} />
}
