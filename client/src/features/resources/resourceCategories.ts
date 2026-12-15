export function normalizeCategory(category: string): string {
  return category.trim().toLowerCase();
}

export function categoryLabel(category: string): string {
  switch (normalizeCategory(category)) {
    case 'room':
      return 'Rooms';
    case 'bench':
      return 'Benches';
    case 'equipment':
      return 'Equipment';
    default:
      return category;
  }
}

export function categoryDescription(category: string): string {
  switch (normalizeCategory(category)) {
    case 'room':
      return 'Meeting, teaching, and collaboration spaces';
    case 'bench':
      return 'Shared lab workspaces within teaching labs';
    case 'equipment':
      return 'Standalone instruments and event equipment';
    default:
      return `Browse ${category} resources`;
  }
}
