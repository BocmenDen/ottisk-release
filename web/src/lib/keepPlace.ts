const READABLE = '.block p, .block li, .block-head';

const READING_LINE = 0.3;

const MIN_SCROLL = 80;

export function keepReadingPlace(page: HTMLElement): () => void {
  let anchor: Element | null = null;

  let anchorAt = 0;
  let height = 0;
  const positionOf = (element: Element) => element.getBoundingClientRect().top + window.scrollY;
  const remember = () => {
    const line = window.innerHeight * READING_LINE;
    anchor = Array.from(page.querySelectorAll(READABLE)).find((element) => element.getBoundingClientRect().bottom > line) ?? null;
    anchorAt = anchor ? positionOf(anchor) : 0;
    height = page.offsetHeight;
  };

  const onScroll = () => { if (page.offsetHeight === height) remember(); };

  const observer = new ResizeObserver(() => {
    if (anchor?.isConnected && window.scrollY > MIN_SCROLL) {
      const shift = positionOf(anchor) - anchorAt;
      if (Math.abs(shift) >= 1) window.scrollBy({ top: shift, behavior: 'instant' });
    }
    remember();
  });
  observer.observe(page);
  window.addEventListener('scroll', onScroll, { passive: true });
  return () => { observer.disconnect(); window.removeEventListener('scroll', onScroll); };
}
