// The Cloudflare beacon runs only on the public GitHub Pages site.
if (location.origin === 'https://tanujranjith.github.io' &&
    location.pathname.startsWith('/Sutra-Island/site/')) {
  const beacon = document.createElement('script');
  beacon.type = 'module';
  beacon.src = 'https://static.cloudflareinsights.com/beacon.min.js';
  beacon.setAttribute('data-cf-beacon', '{"token":"c123d46a11394c628a47ee8cb6fd83b8"}');
  document.head.appendChild(beacon);
}
