import { useState } from 'react'
import type { Post, PostImage } from './shared'
import { isVideo } from './shared'
import { VideoPlayer, VideoPoster } from './PostVideo'

function AttachedImage({ image, previewLabel, onPreview, expanded, autoPlay }: {
  image: PostImage; previewLabel: string; onPreview?: () => void; expanded: boolean; autoPlay: boolean
}) {
  const { url, alt } = image
  const [failedUrl, setFailedUrl] = useState<string>()
  const video = isVideo(image)
  if (video && expanded) return <VideoPlayer image={image} autoPlay={autoPlay} />
  if (failedUrl === url) return <span className="post-image-unavailable">{video ? 'Video unavailable' : 'Image unavailable'}</span>
  const media = video
    ? <VideoPoster image={image} onFail={() => setFailedUrl(url)} />
    : <img src={url} alt={alt?.trim() || 'Image attached to this post'} loading="lazy"
      referrerPolicy="no-referrer" onError={() => setFailedUrl(url)} />
  return onPreview
    ? <button type="button" className="post-image-preview" aria-label={previewLabel} aria-haspopup="dialog" onClick={onPreview}>{media}</button>
    : media
}

function galleryLabel(images: PostImage[]) {
  const videos = images.filter(isVideo).length
  if (videos === 0) return `${images.length} attached ${images.length === 1 ? 'image' : 'images'}`
  if (videos === images.length) return `${videos} attached ${videos === 1 ? 'video' : 'videos'}`
  return `${images.length} attachments`
}

export default function PostImages({ post, expanded = false, autoPlay = expanded, onPreview }: {
  post: Post; expanded?: boolean; autoPlay?: boolean; onPreview?: (image: PostImage) => void
}) {
  const images = post.images?.slice(0, 4)
  if (!images?.length) return null
  return <span className={`post-images ${expanded ? 'post-images-expanded' : ''} image-count-${images.length}`}
    role="group" aria-label={galleryLabel(images)}>
    {images.map((image, index) => <AttachedImage key={`${image.url}-${index}`} image={image} expanded={expanded} autoPlay={autoPlay}
      previewLabel={`Preview ${isVideo(image) ? 'video' : 'image'} ${index + 1} of ${images.length} by ${post.authorName}`}
      onPreview={onPreview ? () => onPreview(image) : undefined} />)}
  </span>
}
