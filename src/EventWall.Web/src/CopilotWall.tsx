import { useEffect, useMemo, useRef, useState } from 'react'
import type { MouseEvent, ReactNode, SyntheticEvent } from 'react'
import { GiftIcon, LinkExternalIcon, PinFillIcon, PinIcon, ScreenFullIcon, ScreenNormalIcon, XIcon } from '@primer/octicons-react'
import { Button, Grid, Heading, Hero, SubdomainNavBar, Text, ThemeProvider } from '@primer/react-brand/esm'
import { QRCodeSVG } from 'qrcode.react'
import type { EventInfo, Post, Promo, Source } from './shared'
import PostIdentity, { SourceIcon } from './PostIdentity'
import PostImages from './PostImages'
import { formatWallPostText } from './wallPostText'
import promoGift from './assets/copilotday/promo-gift.png'
import './CopilotWall.css'

type QuestionAccent = 'green' | 'purple' | 'blue' | 'pink' | 'orange'
const questionAccents: readonly QuestionAccent[] = ['green', 'purple', 'blue', 'pink', 'orange']
const hashtagSources: readonly Source[] = ['X', 'Bluesky', 'Mastodon']
const chatSources: readonly Source[] = ['YouTube']
// Month names keep dates unambiguous; numeric day/month order reads differently by region.
const postDate = new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric' })
const postTime = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit' })
const postDateTime = new Intl.DateTimeFormat('en-US', { dateStyle: 'long', timeStyle: 'short' })

function createQuestionAccents(count: number) {
  const accents: QuestionAccent[] = []
  for (let index = 0; index < count; index += 1) {
    // Avoid matching neighbors in the one-, two-, and four-column layouts.
    const neighbors = [accents[index - 1], accents[index - 2], accents[index - 4]]
    const available = questionAccents.filter(accent => !neighbors.includes(accent))
    accents.push(available[Math.floor(Math.random() * available.length)])
  }
  return accents
}

function postedAt(post: Post) {
  return post.sourceCreatedAtUtc ?? post.receivedAtUtc
}

function timeAgo(posted: string, now: number) {
  const minutes = Math.max(0, Math.floor((now - new Date(posted).getTime()) / 60_000))
  if (minutes === 0) return 'Just now'
  if (minutes >= 1440) return null
  const unit = minutes < 60 ? 'minute' : 'hour'
  const amount = unit === 'minute' ? minutes : Math.floor(minutes / 60)
  return new Intl.RelativeTimeFormat('en', { numeric: 'always', style: 'narrow' }).format(-amount, unit)
}

function QuestionMetadata({ post, now, action }: { post: Post; now?: number; action?: ReactNode }) {
  const posted = postedAt(post)
  const postedDate = new Date(posted)
  const relative = now === undefined ? null : timeAgo(posted, now)
  const date = postDate.format(postedDate)
  const time = postTime.format(postedDate)
  const local = post.source === 'Portal' || post.source === 'Manual'
  const stamp = <time className="cdw-question-date" dateTime={posted}
    aria-label={`${local ? 'Submitted' : 'Posted'} ${relative ?? `${date} at ${time}`}`} title={postDateTime.format(postedDate)}>
    {relative ?? <><span>{date}</span><span>{time}</span></>}
  </time>
  return <div className="cdw-question-meta">
    <div className="cdw-question-byline">
      <span className="cdw-question-identity"><PostIdentity post={post} /></span>
      <Text as="p" variant="muted" size="100" className="cdw-question-author">{post.authorName}</Text>
    </div>
    {action ? <div className="cdw-question-corner">{stamp}{action}</div> : stamp}
  </div>
}

function PinToggle({ pinned, onToggle }: { pinned: boolean; onToggle: () => void }) {
  const Icon = pinned ? PinFillIcon : PinIcon
  return <button type="button" className="cdw-pin-button" aria-pressed={pinned} aria-label={pinned ? 'Unpin post' : 'Pin post'}
    title={pinned ? 'Unpin from the top of the wall' : 'Pin to the top of the wall'} onClick={onToggle}>
    <Icon size={16} aria-hidden="true" />
  </button>
}

function focusPostOpen(root: HTMLElement | null, id: string) {
  const target = [...(root?.querySelectorAll<HTMLButtonElement>('[data-post-open]') ?? [])].find(button => button.dataset.postOpen === id)
  target?.focus({ preventScroll: true })
}

function useModal(onClose: () => void) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const element = dialog.current
    if (element && !element.open) element.showModal()
    return () => element?.close()
  }, [])
  return {
    ref: dialog,
    onCancel: (event: SyntheticEvent) => { event.preventDefault(); onClose() },
    onClick: (event: MouseEvent<HTMLDialogElement>) => { if (event.target === event.currentTarget) onClose() },
  }
}

function QuestionDialog({ post, accent, pinned, onTogglePin, onClose }: {
  post: Post
  accent: QuestionAccent
  pinned: boolean
  onTogglePin: () => void
  onClose: () => void
}) {
  const modal = useModal(onClose)
  const text = formatWallPostText(post.text)
  return <dialog {...modal} className="cdw-dialog" data-accent={accent} aria-label={`Question from ${post.authorName}`}
    aria-describedby={text ? 'cdw-expanded-question-text' : undefined}>
    <header className="cdw-dialog-header">
      <QuestionMetadata post={post} />
      <Button type="button" variant="subtle" size="small" className="cdw-dialog-close" aria-label="Close question" onClick={onClose} autoFocus>
        <XIcon size={20} aria-hidden="true" />
      </Button>
    </header>
    <div className="cdw-dialog-body">
      {text && <p id="cdw-expanded-question-text" className="cdw-question-full-text">{text}</p>}
      <div className="cdw-dialog-media"><PostImages post={post} expanded /></div>
      <div className="cdw-dialog-actions">
        {post.sourceUrl && <a className="cdw-question-source-link" href={post.sourceUrl} target="_blank" rel="noreferrer">
          Open original post
          <LinkExternalIcon size={16} aria-hidden="true" />
          <span className="visually-hidden"> (opens in a new tab)</span>
        </a>}
        <Button type="button" variant="secondary" size="small" className="cdw-dialog-pin" aria-pressed={pinned}
          leadingVisual={pinned ? <PinFillIcon size={16} /> : <PinIcon size={16} />} onClick={onTogglePin}>
          {pinned ? 'Unpin post' : 'Pin post'}
        </Button>
      </div>
    </div>
  </dialog>
}

function PromoDialog({ promo, onClose }: { promo: Promo; onClose: () => void }) {
  const modal = useModal(onClose)
  return <dialog {...modal} className="cdw-dialog cdw-promo-dialog" aria-label={`Promo: ${promo.title}`} aria-describedby="cdw-promo-description">
    <header className="cdw-dialog-header">
      <Hero.Eyebrow className="cdw-promo-dialog-label">PROMO</Hero.Eyebrow>
      <Button type="button" variant="subtle" size="small" className="cdw-dialog-close" aria-label="Close promo" onClick={onClose} autoFocus>
        <XIcon size={20} aria-hidden="true" />
      </Button>
    </header>
    <div className="cdw-dialog-body cdw-promo-dialog-body" data-has-qr={Boolean(promo.url)}>
      <div className="cdw-promo-details">
        <Heading as="h2" size="4" className="cdw-promo-dialog-title">{promo.title}</Heading>
        <Text as="p" id="cdw-promo-description" size="200">{promo.description}</Text>
      </div>
      {promo.url && <figure className="cdw-promo-qr">
        <a href={promo.url} target="_blank" rel="noopener noreferrer" aria-label={`Open ${promo.title} (opens in a new tab)`}>
          <QRCodeSVG value={promo.url} size={240} level="L" marginSize={2} bgColor="#ffffff" fgColor="#000000"
            role="img" aria-label={`QR code for ${promo.url}`} />
        </a>
        <figcaption>Scan to view this offer</figcaption>
      </figure>}
    </div>
  </dialog>
}

function WallPromoCards({ promos }: { promos: Promo[] }) {
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const trigger = useRef<HTMLButtonElement | null>(null)
  const selected = promos.find(promo => promo.id === selectedId)
  return <section className="cdw-promos" aria-label="Promotional blurbs">
    <div className="cdw-promo-cards" data-count={Math.min(promos.length, 2)}>
      {promos.map(promo => <article key={promo.id} className="cdw-question-card cdw-promo-card">
        <div className="cdw-question-face cdw-promo-face">
          <img src={promoGift} alt="" width={48} height={48} className="cdw-promo-icon" />
          <Heading as="h3" size="6" className="cdw-promo-title">
            <button type="button" className="cdw-question-open" aria-haspopup="dialog"
              onClick={event => { trigger.current = event.currentTarget; setSelectedId(promo.id) }}>
              {promo.title}
            </button>
          </Heading>
        </div>
      </article>)}
    </div>
    {selected && <PromoDialog key={selected.id} promo={selected} onClose={() => {
      setSelectedId(null)
      trigger.current?.focus()
    }} />}
  </section>
}

function WallPinnedCards({ posts, onOpen, onUnpin }: {
  posts: Post[]
  onOpen: (post: Post, trigger: HTMLButtonElement) => void
  onUnpin: (id: string) => void
}) {
  return <section className="cdw-pinned" aria-label="Pinned posts">
    <div className="cdw-promo-cards" data-count={Math.min(posts.length, 2)}>
      {posts.map(post => {
        const text = formatWallPostText(post.text)
        return <article key={post.id} className="cdw-question-card cdw-promo-card cdw-pinned-card" aria-labelledby={`wall-pinned-${post.id}`}>
          <div className="cdw-question-face cdw-promo-face">
            <span className="cdw-question-identity"><PostIdentity post={post} /></span>
            <div className="cdw-pinned-copy">
              <Text as="p" variant="muted" size="100" className="cdw-question-author">{post.authorName}</Text>
              <Heading as="h3" size="6" id={`wall-pinned-${post.id}`} className="cdw-promo-title">
                <button type="button" className="cdw-question-open" data-post-open={post.id} aria-haspopup="dialog"
                  aria-label={text ? undefined : `Open post by ${post.authorName}`} onClick={event => onOpen(post, event.currentTarget)}>
                  <span className="cdw-pinned-excerpt">{text}</span>
                </button>
              </Heading>
            </div>
            <PinToggle pinned onToggle={() => onUnpin(post.id)} />
          </div>
        </article>
      })}
    </div>
  </section>
}

function WallControls({ newCount, offline, error, onRefresh, promosVisible, onTogglePromos }: {
  newCount: number
  offline: boolean
  error: string
  onRefresh: () => void
  promosVisible: boolean
  onTogglePromos: () => void
}) {
  const [immersive, setImmersive] = useState(false)
  const [fullscreenError, setFullscreenError] = useState('')

  useEffect(() => {
    const syncFullscreen = () => setImmersive(document.fullscreenElement === document.documentElement)
    syncFullscreen()
    document.addEventListener('fullscreenchange', syncFullscreen)
    return () => document.removeEventListener('fullscreenchange', syncFullscreen)
  }, [])

  async function toggleImmersiveMode() {
    setFullscreenError('')
    if (document.fullscreenElement === document.documentElement) {
      try {
        await document.exitFullscreen()
      } catch {
        setFullscreenError('Could not exit fullscreen. Press Esc to exit.')
      }
      return
    }
    try {
      if (typeof document.documentElement.requestFullscreen !== 'function') throw new Error('Fullscreen unavailable')
      await document.documentElement.requestFullscreen({ navigationUI: 'hide' })
    } catch {
      setFullscreenError('Fullscreen is unavailable in this view. Try opening the wall in a browser tab.')
    }
  }

  const ImmersiveIcon = immersive ? ScreenNormalIcon : ScreenFullIcon
  return <div className="cdw-toolbar">
    <ThemeProvider colorMode="light" className="cdw-navigation-theme">
      <SubdomainNavBar title="" logoHref="https://github.com" fixed={false} fullWidth
        className="cdw-navigation" skipToContentTargetId="wall-content" />
    </ThemeProvider>
    <div className="cdw-toolbar-actions" role="group" aria-label="Live wall controls">
      <div className="cdw-live-status" data-offline={offline} role="status" aria-live="polite" aria-atomic="true"
        title={offline ? `Offline · retrying${error ? ` (${error})` : ''}` : undefined}>
        <span className="cdw-control-content">
          <span className="cdw-live-dot" aria-hidden="true" />
          <span className="cdw-live-label">{offline ? 'OFFLINE' : 'LIVE'}</span>
        </span>
      </div>
      <Button type="button" size="small" variant="secondary" className="cdw-ready-button"
        aria-controls="wall-questions" title={offline ? 'Reconnect' : 'Refresh questions'} onClick={onRefresh}>
        {newCount} new {newCount === 1 ? 'post' : 'posts'}
      </Button>
      <Button type="button" size="small" variant="secondary" className="cdw-icon-button cdw-promo-toggle"
        aria-label="Toggle promos" aria-pressed={promosVisible} aria-controls="wall-promos"
        title={promosVisible ? 'Promos are on' : 'Promos are off'} onClick={onTogglePromos}>
        <GiftIcon size={16} aria-hidden="true" />
      </Button>
      <Button type="button" size="small" variant="secondary" className="cdw-icon-button cdw-immersive-toggle"
        aria-label="Immersive mode" aria-pressed={immersive}
        title={immersive ? 'Exit immersive mode (Esc)' : 'Enter immersive mode'} onClick={() => void toggleImmersiveMode()}>
        <ImmersiveIcon size={16} aria-hidden="true" />
      </Button>
    </div>
    {fullscreenError && <p className="cdw-fullscreen-error" role="alert">{fullscreenError}</p>}
  </div>
}

function LiveWallHero({ event, refreshKey }: { event: EventInfo | null; refreshKey: number }) {
  const questionsHost = event?.submissionSiteUrl ? new URL(event.submissionSiteUrl).host : null
  return <div className="cdw-hero-frame">
    <Grid fullWidth enableGutters={false} columnGap="none" rowGap="none" className="cdw-hero-grid">
      <Grid.Column span={{ xsmall: 12, large: 6 }} className="cdw-hero-submit-column">
        <Hero align="start" className="cdw-submit-hero">
          <Hero.Eyebrow className="cdw-live-prompt-heading cdw-hero-eyebrow">Submit a question</Hero.Eyebrow>
          <Hero.Heading className="cdw-submit-title">
            {event?.submissionSiteUrl && questionsHost
              ? <a className="cdw-submit-link" href={event.submissionSiteUrl} target="_blank" rel="noopener noreferrer"
                aria-label={`Submit a question at ${questionsHost} (opens in a new tab)`}>
                <span className="cdw-submit-address">{questionsHost}</span>
              </a>
              : event && <span role="status">Question website address unavailable.</span>}
          </Hero.Heading>
        </Hero>
      </Grid.Column>
      <Grid.Column span={{ xsmall: 12, large: 6 }} className="cdw-hero-social-column">
        <div className="cdw-live-prompts">
          <section className="cdw-live-prompt" aria-labelledby="cdw-ask-live-heading">
            <Heading as="h2" size="6" id="cdw-ask-live-heading" className="cdw-live-prompt-heading">
              Ask live using <span className="cdw-hashtag">{event?.questionHashtag ?? '#communityevent'}</span>
            </Heading>
            <ul className="cdw-live-prompt-socials" aria-label="Social platforms for live questions">
              {hashtagSources.map(source => <li key={source} className="cdw-live-prompt-icon"><SourceIcon source={source} /></li>)}
            </ul>
          </section>
          <section className="cdw-live-prompt" aria-labelledby="cdw-ask-chat-heading">
            <Heading as="h2" size="6" id="cdw-ask-chat-heading" className="cdw-live-prompt-heading">
              Ask with <span className="cdw-hashtag">#question</span>
            </Heading>
            <ul className="cdw-live-prompt-socials" aria-label="Live chat platforms for #question">
              {chatSources.map(source => <li key={source} className="cdw-live-prompt-icon"><SourceIcon source={source} /></li>)}
            </ul>
          </section>
        </div>
      </Grid.Column>
    </Grid>
    <div key={refreshKey} className="cdw-color-divider" data-testid="wall-divider" aria-hidden="true">
      <div className="cdw-color-segments" />
    </div>
  </div>
}

function readPromoPreference(key: string) {
  try {
    return localStorage.getItem(key) !== 'false'
  } catch {
    return true
  }
}

export default function CopilotWall({ event, items, pinnedItems, promos, newCount, offline, error, loading, onRefresh, onTogglePin }: {
  event: EventInfo | null
  items: Post[]
  pinnedItems: Post[]
  promos: Promo[]
  newCount: number
  offline: boolean
  error: string
  loading: boolean
  onRefresh: () => Promise<void> | void
  onTogglePin: (id: string) => void
}) {
  const promoKey = `eventwall:promos:${event?.slug ?? 'communityevent'}`
  const [promosVisible, setPromosVisible] = useState(() => readPromoPreference(promoKey))
  const [refreshKey, setRefreshKey] = useState(0)
  const [entered, setEntered] = useState(() => !('IntersectionObserver' in window))
  const [expanded, setExpanded] = useState<{ id: string; accent: QuestionAccent } | null>(null)
  const [now, setNow] = useState(() => Date.now())
  const page = useRef<HTMLDivElement>(null)
  const grid = useRef<HTMLDivElement>(null)
  const expandedTrigger = useRef<HTMLButtonElement | null>(null)
  const pendingFocus = useRef<string | null>(null)
  const accents = useMemo(() => createQuestionAccents(items.length), [items.length])
  const expandedPost = expanded
    ? pinnedItems.find(post => post.id === expanded.id) ?? items.find(post => post.id === expanded.id)
    : undefined
  const promosShown = promosVisible && promos.length > 0
  const laneVisible = promosShown || pinnedItems.length > 0

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 60_000)
    return () => window.clearInterval(timer)
  }, [])

  // Keep keyboard focus on a post as pinning moves it between the lane and the grid.
  useEffect(() => {
    const id = pendingFocus.current
    if (!id) return
    pendingFocus.current = null
    focusPostOpen(page.current, id)
  }, [items, pinnedItems])

  useEffect(() => {
    const element = grid.current
    if (entered || !element) return undefined
    const observer = new IntersectionObserver(entries => {
      if (entries.some(entry => entry.isIntersecting)) {
        setEntered(true)
        observer.disconnect()
      }
    }, { rootMargin: '0px 0px -64px 0px' })
    observer.observe(element)
    return () => observer.disconnect()
  }, [entered, loading])

  function togglePromos() {
    const next = !promosVisible
    setPromosVisible(next)
    try { localStorage.setItem(promoKey, String(next)) } catch { /* The choice still applies for this visit. */ }
  }

  async function showNewPosts() {
    await onRefresh()
    setNow(Date.now())
    setRefreshKey(current => current + 1)
  }

  function togglePinFromCard(id: string) {
    pendingFocus.current = id
    onTogglePin(id)
  }

  return <div className="cdw-page" ref={page}>
    <WallControls newCount={newCount} offline={offline} error={error} onRefresh={() => void showNewPosts()}
      promosVisible={promosVisible} onTogglePromos={togglePromos} />
    {event?.demoMode && <aside className="copilot-demo" aria-label="Demo mode">Demo mode · simulated posts</aside>}
    <main id="wall-content" tabIndex={-1}>
      <LiveWallHero event={event} refreshKey={refreshKey} />
      <section className="cdw-voting" aria-label="Live questions" data-lane-visible={laneVisible}>
        <div className="cdw-lane" hidden={!laneVisible}>
          {pinnedItems.length > 0 && <WallPinnedCards posts={pinnedItems} onUnpin={togglePinFromCard} onOpen={(post, trigger) => {
            expandedTrigger.current = trigger
            setExpanded({ id: post.id, accent: 'green' })
          }} />}
          <div id="wall-promos" hidden={!promosShown}>
            {promosShown && <WallPromoCards promos={promos} />}
          </div>
        </div>
        {loading
          ? <p className="cdw-empty" role="status">Loading the conversation…</p>
          : items.length === 0
            ? pinnedItems.length === 0 && <p className="cdw-empty">Room for a great question. Approved questions will appear here.</p>
            : <div key={refreshKey} ref={grid} id="wall-questions" className="cdw-question-grid"
              data-entered={entered || refreshKey > 0} tabIndex={-1}>
              {items.map((post, index) => {
                const text = formatWallPostText(post.text)
                return <article key={post.id} className="cdw-question-card" aria-labelledby={`wall-question-${post.id}`} data-accent={accents[index]}>
                  <div className="cdw-question-face">
                    <QuestionMetadata post={post} now={now} action={<PinToggle pinned={false} onToggle={() => togglePinFromCard(post.id)} />} />
                    <Heading as="h2" size="6" id={`wall-question-${post.id}`} className="cdw-question-title" data-has-media={Boolean(post.images?.length)}>
                      <button type="button" className="cdw-question-open" data-post-open={post.id} aria-haspopup="dialog"
                        aria-label={text ? undefined : `Open post by ${post.authorName}`}
                        onClick={event => {
                          expandedTrigger.current = event.currentTarget
                          setExpanded({ id: post.id, accent: accents[index] })
                        }}>
                        <span className="cdw-question-excerpt">{text}</span>
                      </button>
                    </Heading>
                    {post.images?.length ? <div className="cdw-question-media">
                      <PostImages post={{ ...post, images: post.images.slice(0, 1) }} />
                    </div> : null}
                  </div>
                </article>
              })}
            </div>}
      </section>
    </main>
    {expanded && expandedPost && <QuestionDialog post={expandedPost} accent={expanded.accent}
      pinned={pinnedItems.some(post => post.id === expandedPost.id)} onTogglePin={() => onTogglePin(expandedPost.id)} onClose={() => {
        const id = expanded.id
        setExpanded(null)
        if (expandedTrigger.current?.isConnected) expandedTrigger.current.focus()
        else focusPostOpen(page.current, id)
      }} />}
  </div>
}
