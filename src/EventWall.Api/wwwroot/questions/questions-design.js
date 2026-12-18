class QuestionDivider extends HTMLElement {
  connectedCallback() {
    const lifecycle = this.lifecycle = new AbortController()
    queueMicrotask(() => {
      if (this.isConnected && !lifecycle.signal.aborted) this.initialize()
    })
  }

  initialize() {
    this.visible = false
    this.frame = null
    this.reducedMotion = matchMedia('(prefers-reduced-motion: reduce)')
    this.button = this.querySelector('button')
    if (!this.button || !('IntersectionObserver' in window)) return

    const signal = this.lifecycle.signal
    const options = { signal }
    this.button.addEventListener('click', () => {
      const paused = this.dataset.pulsePaused !== 'true'
      this.dataset.pulsePaused = String(paused)
      this.button.setAttribute('aria-pressed', String(paused))
      this.button.setAttribute('aria-label', paused ? 'Resume pulse' : 'Pause pulse')
      this.button.title = paused ? 'Resume pulse' : 'Pause pulse'
    }, options)
    this.reducedMotion.addEventListener('change', () => this.updateMotion(), options)
    document.addEventListener('visibilitychange', () => this.updateMotion(), options)
    this.observer = new IntersectionObserver(entries => {
      this.visible = entries.some(entry => entry.isIntersecting)
      this.updateMotion()
    }, { threshold: 0.1 })

    const duck = new Image()
    duck.src = '/questions/divider-duck.png'
    duck.decode().then(() => {
      if (!this.isConnected || signal.aborted) return
      this.dataset.motionEnabled = 'true'
      this.observer.observe(this)
      this.updateMotion()
    }).catch(error => {
      if (signal.aborted) return
      console.error('Could not load the question divider illustration.', error)
      this.dataset.artworkFailed = 'true'
    })
  }

  updateMotion() {
    const active = this.visible && !document.hidden && !this.reducedMotion.matches
    this.dataset.motionActive = String(active)
    this.button.hidden = this.reducedMotion.matches
    cancelAnimationFrame(this.frame)
    if (active) this.frame = requestAnimationFrame(() => this.revealColors())
  }

  revealColors() {
    const duck = this.querySelector('.question-duck')
    const animation = duck?.getAnimations()[0]
    if (!animation) return
    const transform = new DOMMatrix(getComputedStyle(duck).transform)
    let front = 600.000183 + 95.370544 + transform.e - (50.009815 + 91.643944 / 2 + transform.f) * (25 / 52)
    const finished = animation.effect.getComputedTiming().progress === 1
    if (finished) front = 2000
    const previous = Number(this.style.getPropertyValue('--reveal-front') || -1000)
    this.style.setProperty('--reveal-front', String(Math.max(previous, front)))
    if (!finished) this.frame = requestAnimationFrame(() => this.revealColors())
  }

  disconnectedCallback() {
    this.lifecycle?.abort()
    this.observer?.disconnect()
    cancelAnimationFrame(this.frame)
  }
}

customElements.define('question-divider', QuestionDivider)
