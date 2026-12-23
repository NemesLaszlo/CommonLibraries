const byId = id => document.getElementById(id);

async function call(url, options) {
  const response = await fetch(url, options);
  const body = await response.json();
  if (!response.ok) throw new Error(`${body.error}: ${body.message}`);
  return body;
}

async function showBooks() {
  const page = await call('api/books?orderBy=Year&orderByAsc=false&count=10');
  byId('books').replaceChildren(...page.items.map(book => {
    const row = document.createElement('tr');
    row.append(...[book.title, book.author, book.year].map(text => {
      const cell = document.createElement('td');
      cell.textContent = text;
      return cell;
    }));
    return row;
  }));
  byId('total').textContent = `The newest 10 of ${page.totalItemCount} books`;
}

byId('import').addEventListener('click', async () => {
  // Each answer comes when the job is done, or after two seconds, so there is no need to wait between the calls.
  let job = await call('api/imports', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ count: 200 })
  });
  while (job.status === 'Running') {
    byId('progress').textContent = job.progress ? `${job.progress.done} of ${job.progress.total}` : 'Starting';
    job = await call(`api/imports/${job.id}`);
  }
  byId('progress').textContent = job.status === 'Success' ? 'Done' : job.error?.message ?? job.status;
  await showBooks();
});

showBooks();
