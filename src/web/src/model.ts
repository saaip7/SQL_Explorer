export interface Position {
  offset: number;
  line: number;
  column: number;
}

export interface Span {
  start: Position;
  end: Position;
}

export interface Statement {
  id: number;
  kind: string;
  span: Span | null;
  blocks: { kind: 'body' | 'then' | 'else' | 'try' | 'catch'; statements: Statement[] }[];
}

export interface Relation {
  id: number;
  name: string;
  kind: 'table' | 'temporaryTable' | 'cte';
  scopeId: number;
}

export interface Access {
  id: number;
  statementId: number;
  relationId: number;
  kind: 'read' | 'write';
  span: Span | null;
  alias: string | null;
}

export interface Clause {
  statementId: number;
  label: string;
  span: Span | null;
  condition: Span | null;
}

export interface Mapping {
  statementId: number;
  branch: number;
  ordinal: number;
  targetName: string | null;
  expression: Span | null;
  references: { span: Span | null; accessId: number | null }[];
}

export interface AnalysisDocument {
  schemaVersion: string;
  dialect: string;
  source: { name: string; text: string };
  syntaxDiagnostics: { number: number; message: string; position: Position }[];
  analysisDiagnostics: { statementId: number; kind: string; message: string; span: Span | null }[];
  batches: { number: number; statements: Statement[] }[];
  relations: Relation[];
  accesses: Access[];
  dependencies: { fromAccessId: number; toAccessId: number; kind: string }[];
  clauses: Clause[];
  mappings: Mapping[];
}

export type Selection =
  | { kind: 'statement'; id: number; span?: Span | null }
  | { kind: 'relation'; id: number }
  | { kind: 'access'; ids: number[] };

export function flatten(statements: Statement[]): Statement[] {
  return statements.flatMap(statement => [statement, ...statement.blocks.flatMap(block => flatten(block.statements))]);
}

export function slice(source: string, span: Span | null | undefined) {
  return span ? source.slice(span.start.offset, span.end.offset) : '';
}

export function lineRange(span: Span | null | undefined) {
  if (!span) return '';
  const endLine = span.end.column === 1 && span.end.line > span.start.line ? span.end.line - 1 : span.end.line;
  return endLine === span.start.line ? `L${span.start.line}` : `L${span.start.line}–${endLine}`;
}

const names: Record<string, string> = {
  CreateOrAlterProcedureStatement: 'CREATE OR ALTER PROCEDURE',
  CreateProcedureStatement: 'CREATE PROCEDURE',
  AlterProcedureStatement: 'ALTER PROCEDURE',
  BeginEndBlockStatement: 'BEGIN / END',
  TryCatchStatement: 'TRY / CATCH',
  ExecuteStatement: 'EXEC',
  PredicateSetStatement: 'SET',
  IfStatement: 'IF',
  WhileStatement: 'WHILE',
};

export function statementName(statement: Statement) {
  return names[statement.kind] ?? statement.kind.replace(/Statement$/, '').replace(/([a-z])([A-Z])/g, '$1 $2').toUpperCase();
}

export function relationRole(relation: Relation, accesses: Access[]) {
  if (relation.kind === 'temporaryTable') return 'Temp table';
  if (relation.kind === 'cte') return 'CTE';
  const related = accesses.filter(access => access.relationId === relation.id);
  if (related.every(access => access.kind === 'read')) return related.length ? 'Source table' : 'Table';
  return related.some(access => access.kind === 'read') ? 'Read / write table' : 'Target table';
}

export async function analyze(name: string, sql: string, signal: AbortSignal): Promise<AnalysisDocument> {
  const response = await fetch('/api/analyze', {
    method: 'POST', signal, headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ name, sql }),
  });
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new Error(problem?.error ?? 'The local analyzer could not open this file.');
  }
  const document: AnalysisDocument = await response.json();
  if (document.schemaVersion !== '0.1') throw new Error('The viewer and analyzer versions do not match.');
  return document;
}

export async function readSqlFile(file: File) {
  if (file.size > 2_000_000) throw new Error('Choose a SQL file under 2 MB or a smaller excerpt.');
  const bytes = new Uint8Array(await file.arrayBuffer());
  if (bytes[0] === 255 && bytes[1] === 254) return new TextDecoder('utf-16le').decode(bytes);
  if (bytes[0] === 254 && bytes[1] === 255) return new TextDecoder('utf-16be').decode(bytes);
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  } catch {
    return new TextDecoder('windows-1252').decode(bytes);
  }
}
