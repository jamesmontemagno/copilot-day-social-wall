# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

- Event attendees who want to follow approved social posts and submit questions during a live event.
- Event staff who collect, review, approve, reject, and withdraw audience content.

## Product Purpose

Event Social Post Wall brings event-related audience posts into a public live wall and provides a separate question-submission experience. Staff moderate collected content through a private console before it appears publicly.

## Positioning

The product combines multiple event communication sources with human moderation and a separate attendee question portal, while keeping public, submission, and admin deployments isolated.

## Operating Context

The public wall and question portal are used alongside a live event. Staff operate the admin console to configure approved sources and moderate the queue. Local demo mode uses simulated content; hosted social collection remains explicitly configured and policy-approved.

## Capabilities and Constraints

- Social posts and questions are held for staff review before public display.
- Public, Submission, and Admin are separate deployments with role-specific assets and API behavior.
- Event name, hashtag, URLs, and theme are configuration; the database is scoped to one event slug.
- Provider collection, analytics, and exports retain their separate policy and spend gates.
- Event-window settings may scope collection and the records shown in the wall, queue, reports, and exports.

## Brand Commitments

- GitHub Copilot Day is the default event theme; a neutral community fallback remains available.
- For GitHub Copilot Day, use official Primer Brand components where applicable, shared Primer tokens, Mona Sans, and the GitHub mark. Keep attendee-facing surfaces readable and Admin task-focused. The pausable Ducky divider on the Copilot Day Q&A page is the only exception to the rule against decorative artwork, mascots, patterns, or ambient animation. The Q&A page is light-only. Keep functional interaction feedback and light/dark controls on Wall and Admin, with no style dropdown. Preserve the existing Community theme.
- Official GitHub artwork and marks remain GitHub-owned and are not covered by this repository's MIT license.

## Evidence on Hand

- GitHub Copilot Day event page: https://github.com/events/github-copilot-day/2026-12
- Event date: December 15, 2026, 8:00 AM PT.
- Official page tagline: “Watch real workflows in action, then try them yourself with demos, example code, and step-by-step guides.”

## Product Principles

- Human moderation decides what appears on the public wall.
- Keep attendee-facing, public, and staff capabilities separated by deployment role.
- Keep provider data collection opt-in and policy-approved.
- Keep event branding and event terms configurable rather than replacing generic defaults.

## Accessibility & Inclusion

Preserve keyboard access, visible focus, readable contrast in light and dark modes, and reduced-motion behavior across the themed experiences.
