import { useEffect, useState } from 'react'
import type { ButtonHTMLAttributes, HTMLAttributes, ReactNode } from 'react'
import { Button, SubdomainNavBar, ThemeProvider } from '@primer/react-brand/esm'
import { MarkGithubIcon } from '@primer/octicons-react'
import type { Icon } from '@primer/octicons-react'
import type { Theme } from './theme'
import ThemeToggle from './ThemeToggle'
import type { EventInfo } from './shared'

export function PrimerSurface({ enabled, forceMode, children }: { enabled: boolean; forceMode?: Theme; children: ReactNode }) {
  const [mode, setMode] = useState<Theme>(() => forceMode ?? (document.documentElement.dataset.theme === 'light' ? 'light' : 'dark'))
  useEffect(() => {
    if (!enabled) return
    const root = document.documentElement
    const sync = () => {
      const next = forceMode ?? (root.dataset.theme === 'light' ? 'light' : 'dark')
      root.dataset.colorMode = next
      setMode(next)
    }
    sync()
    const observer = new MutationObserver(sync)
    observer.observe(root, { attributes: true, attributeFilter: ['data-theme'] })
    return () => { observer.disconnect(); delete root.dataset.colorMode }
  }, [enabled, forceMode])
  if (!enabled) return children
  return <ThemeProvider colorMode={mode} className="primer-surface">
    <link rel="stylesheet" href="/copilotday/primer.css" />
    {children}
  </ThemeProvider>
}

export function CopilotNavigation({ event }: { event: EventInfo }) {
  return <div className="copilot-navigation">
    <SubdomainNavBar title={event.name} titleHref="/" logoHref="https://github.com"
      fixed={false} skipToContentTargetId="wall-content" trailingComponent={<ThemeToggle />}>
      {event.submissionSiteUrl && <SubdomainNavBar.PrimaryAction href={event.submissionSiteUrl}>Submit a question</SubdomainNavBar.PrimaryAction>}
    </SubdomainNavBar>
    {event.demoMode && <aside className="copilot-demo" aria-label="Demo mode">Demo mode · simulated posts</aside>}
  </div>
}

function newTabProps(label: string) {
  // SubdomainNavBar actions type only HTMLAttributes but forward anchor attributes to the rendered link.
  return { target: '_blank', rel: 'noopener noreferrer', 'aria-label': `${label} (opens in a new tab)` } as HTMLAttributes<HTMLAnchorElement>
}

export function CopilotAdminNavigation({ event }: { event: EventInfo }) {
  return <div className="copilot-navigation">
    <SubdomainNavBar title={event.name} titleHref="/" logoHref="https://github.com"
      fixed={false} skipToContentTargetId="admin-content" trailingComponent={<ThemeToggle />}>
      <SubdomainNavBar.Link href="/" aria-current="page">Staff console</SubdomainNavBar.Link>
      {event.submissionSiteUrl && <SubdomainNavBar.SecondaryAction href={event.submissionSiteUrl} {...newTabProps('Open questions portal')}>
        Open questions portal
      </SubdomainNavBar.SecondaryAction>}
      {event.wallSiteUrl && <SubdomainNavBar.PrimaryAction href={event.wallSiteUrl} {...newTabProps('Open wall')}>
        Open wall
      </SubdomainNavBar.PrimaryAction>}
    </SubdomainNavBar>
    {event.demoMode && <aside className="copilot-demo" aria-label="Demo mode">Demo mode · simulated posts</aside>}
  </div>
}

type EventButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  copilot: boolean
  leadingVisual?: Icon
  trailingVisual?: Icon
}

export function EventButton({ copilot, className, children, leadingVisual, trailingVisual, ...props }: EventButtonProps) {
  return copilot
    ? <Button {...props} variant="secondary" leadingVisual={leadingVisual} trailingVisual={trailingVisual}>{children}</Button>
    : <button {...props} className={className}>{children}</button>
}

const credits = [
  ['ASP.NET Core', 'https://dotnet.microsoft.com/apps/aspnet'],
  ['Blazor Server', 'https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor'],
  ['React', 'https://react.dev/'],
  ['TypeScript', 'https://www.typescriptlang.org/'],
  ['Aspire', 'https://aspire.dev/'],
] as const

// Mirrors QuestionFooter.razor so all three sites share one footer; Primer's MinimalFooter only allows plain links beside the logo.
export function CopilotFooter() {
  return <div className="copilot-footer">
    <footer className="copilot-site-footer" aria-label="Technology and acknowledgements">
      <div className="copilot-site-footer-top">
        <a className="copilot-site-footer-logo" href="https://github.com" aria-label="GitHub"><MarkGithubIcon size={24} /></a>
        <div className="copilot-site-footer-end">
          <p className="copilot-site-footer-credits">
            Built with {credits.map(([name, href], index) => <span key={name}>
              {index > 0 && (index === credits.length - 1 ? ' and ' : ', ')}
              <a href={href}>{name}</a>
            </span>)}, with AI-assisted development by <a href="https://github.com/features/copilot">GitHub Copilot</a>.
          </p>
          <a className="copilot-site-footer-meta" href={`${import.meta.env.BASE_URL}THIRD-PARTY-NOTICES.txt`}>Third-party licenses and notices</a>
        </div>
      </div>
      <p className="copilot-site-footer-meta copilot-site-footer-bottom">GitHub marks belong to GitHub. Application code is MIT licensed.</p>
    </footer>
  </div>
}
