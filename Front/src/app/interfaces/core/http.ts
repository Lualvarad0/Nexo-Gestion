export interface ProblemBody {
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
}

export type Query = Record<string, string | number | boolean | null | undefined>;
