(() => {
  const releasePage = 'https://github.com/tanujranjith/Sutra-Island/releases/latest';
  const api = 'https://api.github.com/repos/tanujranjith/Sutra-Island/releases/latest';
  const title = document.querySelector('#title');
  const message = document.querySelector('#message');
  const retry = document.querySelector('#retry');
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 8000);
  function unavailable() {
    title.textContent = 'Get Sutra Island.';
    message.textContent = 'We couldn’t find the installer automatically. Open the latest release and choose the Sutra-Island-Setup file under Assets.';
    retry.textContent = 'Open latest release ↗';
    retry.href = releasePage;
  }
  fetch(api, {signal: controller.signal})
    .then(response => { if (!response.ok) throw new Error('Release unavailable'); return response.json(); })
    .then(release => {
      const asset = (release.assets || []).find(item =>
        /^Sutra-Island-Setup-v[\w.-]+-win-x64\.exe$/i.test(item.name) &&
        item.state === 'uploaded' &&
        item.browser_download_url === 'https://github.com/tanujranjith/Sutra-Island/releases/download/' + encodeURIComponent(release.tag_name) + '/' + encodeURIComponent(item.name));
      if (!asset) throw new Error('Installer unavailable');
      retry.href = asset.browser_download_url;
      retry.textContent = 'Download installer ↓';
      title.textContent = 'Your download is starting.';
      message.textContent = 'Open the downloaded file and follow the setup instructions. If it doesn’t start, use the button below.';
      window.location.assign(asset.browser_download_url);
    })
    .catch(unavailable)
    .finally(() => clearTimeout(timeout));
})();
