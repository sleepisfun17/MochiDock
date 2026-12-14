const film = document.getElementById('mochidock');
const timeline = gsap.timeline({ paused: true });
const frameWidth = Number(film.dataset.frameWidth || 940);
const chapterPill = film.querySelector('.chapter-pill');

function readRect(value) {
  return value.split(' ').map(Number);
}

function cropProps(crop, source) {
  const [x, y, width, height] = crop;
  const [sourceWidth, sourceHeight] = source;
  const scale = frameWidth / width;
  return {
    clipHeight: height * scale,
    left: -x * scale,
    top: -y * scale,
    width: sourceWidth * scale,
    height: sourceHeight * scale,
  };
}

function setCrop(windowElement, video, crop, source) {
  const p = cropProps(crop, source);
  windowElement.style.setProperty('--clip-height', `${p.clipHeight}px`);
  Object.assign(video.style, {
    left: `${p.left}px`,
    top: `${p.top}px`,
    width: `${p.width}px`,
    height: `${p.height}px`,
  });
}

for (const windowElement of film.querySelectorAll('.window')) {
  const video = windowElement.querySelector('video');
  const start = Number(video.dataset.start);
  const duration = Number(video.dataset.duration);
  const crop = readRect(windowElement.dataset.crop);
  const source = readRect(windowElement.dataset.source);
  setCrop(windowElement, video, crop, source);

  timeline.set(windowElement, { visibility: 'visible' }, start);
  timeline.set(windowElement, { visibility: 'hidden' }, start + duration);

  const transition = windowElement.dataset.transition || 'cut';
  if (transition === 'slide' && start > 0) {
    timeline.fromTo(windowElement,
      { x: 48, opacity: 0 },
      { x: 0, opacity: 1, duration: 0.24, ease: 'power2.out', immediateRender: false },
      start);
  } else if (transition === 'zoom-out') {
    timeline.fromTo(windowElement,
      { scale: 1.08, opacity: 0.85 },
      { scale: 1, opacity: 1, duration: 0.45, ease: 'power2.out', immediateRender: false },
      start);
  }

  if (windowElement.dataset.cropEnd) {
    const startProps = cropProps(crop, source);
    const endProps = cropProps(readRect(windowElement.dataset.cropEnd), source);
    if (endProps.clipHeight > startProps.clipHeight) {
      windowElement.style.setProperty('--clip-height', `${endProps.clipHeight}px`);
    }
    timeline.to(video, {
      x: endProps.left - startProps.left,
      y: endProps.top - startProps.top,
      scale: endProps.width / startProps.width,
      transformOrigin: '0 0',
      duration,
      ease: 'power1.inOut',
      immediateRender: false,
    }, start);
  }
}

for (const caption of film.querySelectorAll('.caption')) {
  const start = Number(caption.dataset.start);
  if (start > 0) {
    timeline.from(caption, {
      y: 22,
      clipPath: 'inset(12% 0 0 0)',
      opacity: 0,
      duration: 0.22,
      ease: 'power2.out',
      immediateRender: false,
    }, start);
  }
}

for (const cue of JSON.parse(film.dataset.chapters || '[]')) {
  if (chapterPill) timeline.set(chapterPill, { textContent: cue.title }, cue.start);
  timeline.to(document.documentElement, {
    '--glow': cue.glow,
    '--accent': cue.accent,
    duration: cue.start === 0 ? 0 : 0.45,
    ease: 'power1.out',
    immediateRender: false,
  }, cue.start);
}

const outroStart = Number(film.querySelector('.outro').dataset.start);
timeline.from('.outro', { opacity: 0, duration: 0.18, ease: 'power1.out', immediateRender: false }, outroStart);
timeline.from('.outro-logo', { scale: 0.86, duration: 0.5, ease: 'power2.out', immediateRender: false }, outroStart);
timeline.fromTo('.progress-fill', { scaleX: 0 }, { scaleX: 1, duration: Number(film.dataset.duration), ease: 'none' }, 0);

window.__timelines = window.__timelines || {};
window.__timelines[film.dataset.compositionId] = timeline;
