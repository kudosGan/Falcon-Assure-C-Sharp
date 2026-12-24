import { describe, expect, it } from 'vitest';
import fr from './fr.json';
// @ts-expect-error plain JavaScript helper
import { keys } from './keys.mjs';

describe('translations', () => {
  it('has French for every interface string', () => {
    const missing = (keys('src') as string[]).filter((k) => !(k in fr));
    expect(missing).toEqual([]);
  });
  it('keeps the same placeholders', () => {
    for (const [en, value] of Object.entries(fr))
      expect((value.match(/\{\w+\}/g) ?? []).sort()).toEqual((en.match(/\{\w+\}/g) ?? []).sort());
  });
});
