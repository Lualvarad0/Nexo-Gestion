import { Injectable, inject } from '@angular/core';
import type {
  CatalogQuery,
  Product,
  ProductList,
  SaveProduct,
} from '../../interfaces/inventory';
import { Api } from '../core';

@Injectable({ providedIn: 'root' })
export class CatalogApi {
  private readonly api = inject(Api);

  list(query: CatalogQuery) {
    return this.api.get<ProductList>('/catalog/products', { ...query });
  }

  get(id: string) {
    return this.api.get<Product>(`/catalog/products/${id}`);
  }

  create(body: SaveProduct) {
    return this.api.post<Product>('/catalog/products', body);
  }

  update(id: string, body: SaveProduct) {
    return this.api.put<Product>(`/catalog/products/${id}`, body);
  }

  delete(id: string) {
    return this.api.delete<void>(`/catalog/products/${id}`);
  }
}
