import type { Paged } from '../core';

export interface Product {
  id: string;
  code: string;
  name: string;
  category: string;
  supplier: string;
  cost: number;
  cashPrice: number;
  cardPrice: number;
  cardPriceIsManual: boolean;
  tracksSerial: boolean;
  minStock: number;
  source: 'Sistema' | 'Excel';
  createdAt: string;
  photo?: string | null;
}

export interface ProductList {
  page: Paged<Product>;
  categories: string[];
  suppliers: string[];
  cardSurchargePercent: number;
}

export interface SaveProduct {
  photo?: string;
  code: string;
  name: string;
  category: string;
  supplier: string;
  cost: number;
  cashPrice: number;
  cardPrice: number | null;
  tracksSerial: boolean;
  minStock: number;
}

export type SortKey = 'code' | 'name' | 'category' | 'supplier' | 'cost' | 'cashPrice';

export interface CatalogQuery {
  search: string;
  category: string;
  supplier: string;
  source: string;
  sort: SortKey;
  desc: boolean;
  page: number;
  pageSize: number;
}
