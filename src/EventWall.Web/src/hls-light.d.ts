// hls.js's "light" entry has the same API but no "types" export condition.
declare module 'hls.js/light' {
  export * from 'hls.js'
  export { default } from 'hls.js'
}
