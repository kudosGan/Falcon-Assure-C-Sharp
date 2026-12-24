// @vitest-environment jsdom
import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Form } from './ui';

describe('Form', () => {
  it('keeps empty selects and numbers empty instead of sending 0', () => {
    const onSubmit = vi.fn();
    render(<Form submit="Save" onSubmit={onSubmit} initial={{ owner_id: null, maturity: null }} fields={[
      { name: 'owner_id', label: 'Owner', type: 'select', options: [{ value: 1, label: 'A' }] },
      { name: 'maturity', label: 'Maturity', type: 'number' }]} />);
    fireEvent.click(screen.getByText('Save'));
    expect(onSubmit).toHaveBeenCalledWith({ owner_id: null, maturity: null });
  });
});
