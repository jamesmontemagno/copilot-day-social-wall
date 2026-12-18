import { useEffect, useRef } from 'react'
import { XIcon } from '@primer/octicons-react'
import type { Post, PostImage } from './shared'
import PostImages from './PostImages'
import { currentEventTheme } from './skin'

export default function ImagePreview({ post, image, onClose }: { post: Post; image: PostImage; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  function close() {
    dialog.current?.close()
    onClose()
  }

  const kind = image.videoUrl ? 'Video' : 'Image'
  return <dialog ref={dialog} className="post-dialog" aria-label={`${kind} preview`} aria-describedby="image-preview-caption"
    onCancel={event => { event.preventDefault(); close() }} onClick={close}>
    <section className="post-modal image-preview-modal" onClick={event => event.stopPropagation()}>
      <header className="modal-actions">
        <h2>{kind} preview</h2>
        <button className="modal-close" aria-label={`Close ${kind.toLowerCase()} preview`} onClick={close} autoFocus>{currentEventTheme() === 'copilotday' ? <XIcon size={24} aria-hidden="true" /> : '×'}</button>
      </header>
      <div className="image-preview-content">
        <PostImages post={{ ...post, images: [image] }} expanded autoPlay={false} />
        <p id="image-preview-caption">{image.alt?.trim() || `${kind} attached to a post by ${post.authorName}`}</p>
      </div>
    </section>
  </dialog>
}
