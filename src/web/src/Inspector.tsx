import { ArrowDownLeft, ArrowUpRight, ChevronRight, CodeXml, ListTree } from 'lucide-react';
import { type Access, type AnalysisDocument, type Relation, type Selection, type Span, type Statement,
  lineRange, relationRole, slice, statementName } from './model';

type Props = {
  document: AnalysisDocument;
  statements: Map<number, Statement>;
  relations: Map<number, Relation>;
  accesses: Map<number, Access>;
  selection: Selection | null;
  span: Span | null;
  onSelect: (value: Selection) => void;
  onShowSource: (span?: Span | null) => void;
};

export function Inspector({ document, statements, relations, accesses, selection, span, onSelect, onShowSource }: Props) {
  const sql = document.source.text;
  const selectedRelation = selection?.kind === 'relation' ? relations.get(selection.id) : undefined;
  const selectedAccesses = selection?.kind === 'access' ? selection.ids.flatMap(id => accesses.get(id) ?? []) : [];
  const statement = selection?.kind === 'statement' ? statements.get(selection.id) : undefined;
  const statementAccesses = statement ? document.accesses.filter(access => access.statementId === statement.id) : [];
  const relatedAccesses = selectedRelation ? document.accesses.filter(access => access.relationId === selectedRelation.id) : [];
  const clauses = statement ? document.clauses.filter(clause => clause.statementId === statement.id)
    .sort((first, second) => (first.span?.start.offset ?? 0) - (second.span?.start.offset ?? 0)) : [];
  const mappings = statement ? document.mappings.filter(mapping => mapping.statementId === statement.id) : [];
  const range = lineRange(span);

  function accessRow(access: Access, showStatement = false) {
    const related = statements.get(access.statementId);
    const Icon = access.kind === 'read' ? ArrowDownLeft : ArrowUpRight;
    return <button className="access-row" key={access.id}
      onClick={() => onSelect(showStatement && related ? { kind: 'statement', id: related.id, span: access.span }
        : { kind: 'relation', id: access.relationId })}>
      <Icon size={14} className={access.kind} aria-hidden="true" />
      <span>{showStatement && related ? statementName(related) : relations.get(access.relationId)?.name}
        {!showStatement && access.alias && <small> AS {access.alias}</small>}</span>
      <small>{lineRange(access.span)}</small>
    </button>;
  }

  const upstream = selectedAccesses.flatMap(access => document.dependencies
    .filter(dependency => dependency.toAccessId === access.id && dependency.kind !== 'inputToOutput'))
    .map(dependency => ({ kind: dependency.kind, access: accesses.get(dependency.fromAccessId)! }));

  return <aside className="inspector" aria-label="Inspector">
    <div className="side-heading"><ListTree size={17} /><h2>Inspector</h2></div>
    <div className="inspector-scroll" key={selection?.kind === 'statement' || selection?.kind === 'relation' ? `${selection.kind}-${selection.id}` : 'evidence'}>
      {statement && <div className="inspector-title"><span>Statement</span><h3>{statementName(statement)}</h3></div>}
      {selectedRelation && <div className="inspector-title"><span>{relationRole(selectedRelation, document.accesses)}</span><h3>{selectedRelation.name}</h3></div>}
      {selectedAccesses.length > 0 && <div className="inspector-title"><span>Data flow edge</span><h3>Table access</h3></div>}
      {!statement && !selectedRelation && !selectedAccesses.length && <div className="inspector-empty">Select a table, edge, or statement to inspect its evidence.</div>}

      {span && <section className="inspect-section source-preview">
        <div className="inspect-heading"><h4>Source · {range}</h4><button onClick={() => onShowSource(span)}><CodeXml size={15} /> View SQL</button></div>
        <pre>{slice(sql, span).split(/\r\n|\r|\n/).slice(0, 9).join('\n')}</pre>
      </section>}

      {(['read', 'write'] as const).map(kind => {
        const items = [...statementAccesses, ...relatedAccesses, ...selectedAccesses].filter(access => access.kind === kind);
        return items.length > 0 && <section className="inspect-section" key={kind}>
          <div className="inspect-heading"><h4>{kind === 'read' ? 'Reads' : 'Writes'}</h4><span>{items.length}</span></div>
          {items.map(access => accessRow(access, !statement))}
        </section>;
      })}

      {upstream.length > 0 && <section className="inspect-section">
        <div className="inspect-heading"><h4>Producer evidence</h4><span>{upstream.length}</span></div>
        {upstream.map(({ access, kind }, index) => <div className="producer" key={`${access.id}-${index}`}>
          <small>{kind === 'recursiveReference' ? 'Recursive CTE reference' : kind === 'cteDefinition' ? 'CTE definition' : 'Possible earlier write'}</small>
          {accessRow(access, true)}
        </div>)}
      </section>}

      {clauses.length > 0 && <details className="inspect-section" open>
        <summary><ChevronRight size={14} /> Clauses <span>{clauses.length}</span></summary>
        {clauses.map((clause, index) => <button className="detail-row" key={index}
          onClick={() => onSelect({ kind: 'statement', id: clause.statementId, span: clause.condition ?? clause.span })}>
          <b>{clause.label}</b>
          <span>{slice(sql, clause.span)}</span>
          {clause.condition && clause.label.endsWith('JOIN') && <small>ON {slice(sql, clause.condition)}</small>}
        </button>)}
      </details>}

      {mappings.length > 0 && <details className="inspect-section">
        <summary><ChevronRight size={14} /> Field expressions <span>{mappings.length}</span></summary>
        {mappings.map(mapping => <div className="field-row" key={`${mapping.branch}-${mapping.ordinal}`}>
          <button className="detail-row" onClick={() => onSelect({ kind: 'statement', id: mapping.statementId, span: mapping.expression })}>
            <b>{mapping.targetName ?? 'Expression ' + mapping.ordinal}{mapping.branch > 1 ? ` · branch ${mapping.branch}` : ''}</b>
            <span>{slice(sql, mapping.expression)}</span>
          </button>
          {mapping.references.length > 0 && <ul>{mapping.references.map((reference, index) => {
            const access = reference.accessId == null ? undefined : accesses.get(reference.accessId);
            return <li key={index}><code>{slice(sql, reference.span)}</code> <span>{access ? relations.get(access.relationId)?.name : 'Binding unresolved'}</span></li>;
          })}</ul>}
        </div>)}
      </details>}
    </div>
  </aside>;
}
