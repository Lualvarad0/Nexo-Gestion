export function customerLocation(address?: string | null, city?: string | null) {
  const query = [address?.trim(), city?.trim()].filter(Boolean).join(', ');
  return query ? {
    address: query,
    url: 'https://www.google.com/maps/search/?' + new URLSearchParams({ api: '1', query }),
  } : null;
}
