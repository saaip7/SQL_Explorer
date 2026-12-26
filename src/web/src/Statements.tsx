import { useState } from 'react';
import { ChevronRight, GitBranch, ListTree, Search } from 'lucide-react';
import { type Access, type AnalysisDocument, type Relation, type Selection, type Statement, lineRange, statementName } from './model';

type TreeProps = {
  captions: Map<number, string>;
  selectedId: number | undefined;
  onSelect: (value: Selection) => void;
};

function TreeItem({ statement, depth, captions, selectedId, onSelect }: TreeProps & { statement: Statement; depth: number }) {
  const [expanded, setExpanded] = useState(depth < 4);
  return <li>
    <div className={`tree-row${selectedId === statement.id ? ' current' : ''}`}>
      {statement.blocks.length > 0
        ? <button type="button" className="tree-expand" aria-expanded={expanded} aria-label={`${expanded ? 'Collapse' : 'Expand'} ${statementName(statement)}`}
          onClick={() => setExpanded(!expanded)}><ChevronRight size={15} /></button>
        : <span className="tree-leaf" />}
      <button className="tree-statement" aria-pressed={selectedId === statement.id} title={captions.get(statement.id)}
        onClick={() => onSelect({ kind: 'statement', id: statement.id })}>
        <span>{captions.get(statement.id)}</span><small>{lineRange(statement.span)}</small>
      </button>
    </div>
    {expanded && statement.blocks.length > 0 && <div className="tree-children">
      {statement.blocks.map(block => <div key={block.kind}>
        {block.kind !== 'body' && <div className="tree-region"><GitBranch size={11} />{block.kind.toUpperCase()}</div>}
        <ul>{block.statements.map(child => <TreeItem key={child.id} statement={child} depth={depth + 1}
          captions={captions} selectedId={selectedId} onSelect={onSelect} />)}</ul>
      </div>)}
    </div>}
  </li>;
}

export function Statements({ document, statements, relations, selectedId, onSelect }: {
  document: AnalysisDocument;
  statements: Map<number, Statement>;
  relations: Map<number, Relation>;
  selectedId?: number;
  onSelect: (value: Selection) => void;
}) {
  const [filter, setFilter] = useState('');
  const writes = new Map<number, Access>();
  for (const access of document.accesses) {
    if (access.kind === 'write' && relations.get(access.relationId)?.kind !== 'cte') writes.set(access.statementId, access);
  }
  const captions = new Map([...statements].map(([id, statement]) => {
    const write = writes.get(id);
    const relation = write && relations.get(write.relationId);
    return [id, relation ? `${statementName(statement)} INTO ${relation.name}` : statementName(statement)];
  }));

  const query = filter.trim().toLowerCase();
  const matches = query ? [...statements.values()].filter(statement => captions.get(statement.id)?.toLowerCase().includes(query)) : [];
  const matchingRelations = query ? [...relations.values()].filter(relation => relation.name.toLowerCase().includes(query)) : [];
  return <aside className="statements" aria-label="Statement order">
    <div className="side-heading"><ListTree size={17} /><h2>Statements</h2><span>{statements.size}</span></div>
    <div className="tree-search"><Search size={15} /><input aria-label="Find a statement or table" placeholder="Find statement or table" value={filter}
      onChange={event => setFilter(event.target.value)} /></div>
    <div className="tree-scroll">
      {query ? <>
        {matchingRelations.map(relation => <button className="search-result" key={relation.id}
          onClick={() => onSelect({ kind: 'relation', id: relation.id })}><span>{relation.name}</span><small>TABLE</small></button>)}
        <ul>{matches.map(statement => <TreeItem key={statement.id} statement={{ ...statement, blocks: [] }} depth={0}
          captions={captions} selectedId={selectedId} onSelect={onSelect} />)}</ul>
        {!matches.length && !matchingRelations.length && <p className="tree-note">No matches.</p>}
      </> : document.batches.map(batch => <div className="tree-batch" key={batch.number}>
        {document.batches.length > 1 && <div className="tree-region">Batch {batch.number}</div>}
        <ul>{batch.statements.map(statement => <TreeItem key={statement.id} statement={statement} depth={0}
          captions={captions} selectedId={selectedId} onSelect={onSelect} />)}</ul>
      </div>)}
      {!query && !statements.size && <p className="tree-note">No statements available.</p>}
    </div>
  </aside>;
}
