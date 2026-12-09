/** Each name once, in the reader's alphabetical order ("obs" next to "OBS", not after "Zebra"). */
export function sortedNames(names: Iterable<string>): string[] {
  return [...new Set(names)].sort((a, b) => a.localeCompare(b));
}
