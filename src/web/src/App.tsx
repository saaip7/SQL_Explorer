import { lazy, Suspense, useEffect, useMemo, useRef, useState } from 'react';
import { AlertCircle, CodeXml, FileCode2, FolderOpen, Network, ShieldCheck, Workflow } from 'lucide-react';
import { Inspector } from './Inspector';
import { Statements } from './Statements';
import { analyze, flatten, readSqlFile, type AnalysisDocument, type Selection, type Span } from './model';

const Flow = lazy(() => import('./Flow'));
const SourceEditor = lazy(() => import('./SourceEditor'));
type Tab = 'flow' | 'source' | 'diagnostics';

export function App() {
  const [document, setDocument] = useState<AnalysisDocument | null>(null);
  const [tab, setTab] = useState<Tab>('flow');
  const [selection, setSelection] = useState<Selection | null>(null);
  const [sourceOverride, setSourceOverride] = useState<Span | null>(null);
  const [pending, setPending] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const request = useRef<AbortController | null>(null);

  const statements = useMemo(() => new Map(document?.batches.flatMap(batch => flatten(batch.statements))
    .map(statement => [statement.id, statement])), [document]);
  const relations = useMemo(() => new Map(document?.relations.map(relation => [relation.id, relation])), [document]);
  const accesses = useMemo(() => new Map(document?.accesses.map(access => [access.id, access])), [document]);
  const selectedStatement = selection?.kind === 'statement' ? selection.id
    : selection?.kind === 'access' ? accesses.get(selection.ids[0])?.statementId : undefined;
  const selectedSpan = selection?.kind === 'statement' ? selection.span ?? statements.get(selection.id)?.span
    : selection?.kind === 'access' ? accesses.get(selection.ids[0])?.span
      : selection?.kind === 'relation' ? document?.accesses.find(access => access.relationId === selection.id && access.kind === 'write')?.span
        ?? document?.accesses.find(access => access.relationId === selection.id)?.span : null;
  const syntaxCount = document?.syntaxDiagnostics.length ?? 0;
  const diagnosticCount = syntaxCount + (document?.analysisDiagnostics.length ?? 0);
  const lineCount = useMemo(() => document ? document.source.text.split(/\r\n|\r|\n/).length : 0, [document]);

  async function open(name: string, read: (signal: AbortSignal) => Promise<string>) {
    request.current?.abort();
    const controller = new AbortController();
    request.current = controller;
    setError(null);
    setPending(name);
    try {
      const source = await read(controller.signal);
      if (controller.signal.aborted) return;
      const next = await analyze(name, source, controller.signal);
      if (controller.signal.aborted) return;
      setDocument(next);
      const firstWrite = next.accesses.find(access => access.kind === 'write');
      const first = firstWrite?.statementId ?? next.batches[0]?.statements[0]?.id;
      setSelection(first ? { kind: 'statement', id: first } : null);
      setSourceOverride(null);
      setTab(next.syntaxDiagnostics.length ? 'diagnostics' : 'flow');
    } catch (problem) {
      if (!controller.signal.aborted) setError(problem instanceof Error ? problem.message : 'The file could not be opened.');
    } finally {
      if (request.current === controller) setPending(null);
    }
  }

  function example() {
    return open('simple-v2.sql', async signal => {
      const response = await fetch('/samples/simple-v2.sql.txt', { signal });
      if (!response.ok) throw new Error('The bundled example could not be opened.');
      return response.text();
    });
  }

  useEffect(() => {
    void example();
    return () => request.current?.abort();
  }, []);

  function openFile(file: File | undefined) {
    if (file) void open(file.name, () => readSqlFile(file));
  }

  function select(value: Selection) {
    setSourceOverride(null);
    setSelection(value);
  }

  function showSource(span?: Span | null) {
    setSourceOverride(span ?? null);
    setTab('source');
  }

  function locate(offset: number) {
    let closest: number | undefined;
    let length = Infinity;
    for (const statement of statements.values()) {
      const span = statement.span;
      if (!span || offset < span.start.offset || offset >= span.end.offset) continue;
      const size = span.end.offset - span.start.offset;
      if (size < length) {
        closest = statement.id;
        length = size;
      }
    }
    if (closest !== undefined) select({ kind: 'statement', id: closest });
  }

  const tabs = [
    { id: 'flow', label: 'Data flow', icon: Workflow },
    { id: 'source', label: 'SQL source', icon: CodeXml },
    { id: 'diagnostics', label: 'Diagnostics', icon: AlertCircle },
  ] as const;

  return <div className="shell" onDragOver={event => {
    if (event.dataTransfer.types.includes('Files')) event.preventDefault();
  }} onDrop={event => {
    if (event.dataTransfer.files.length > 0) {
      event.preventDefault();
      openFile(event.dataTransfer.files[0]);
    }
  }}>
    <header className="masthead">
      <div className="brand"><span className="brand-mark"><Network size={23} strokeWidth={1.85} /></span><h1>SQL Explorer</h1></div>
      <div className="masthead-actions">
        <span className="local-status"><ShieldCheck size={16} /> Local session</span>
        <button className="example-button" type="button" onClick={() => void example()}>Open example</button>
        <button className="open-button" type="button" onClick={() => fileInput.current?.click()}><FolderOpen size={17} /> Open SQL</button>
        <input ref={fileInput} type="file" accept=".sql,.tsql,.txt,text/plain" aria-label="SQL file" hidden onChange={event => {
          const input = event.currentTarget;
          openFile(input.files?.[0]);
          input.value = '';
        }} />
      </div>
    </header>

    <section className="document-bar" aria-label="Current document">
      <div className="document-identity">
        <span className="document-icon"><FileCode2 size={22} /></span>
        <div><h2 title={document?.source.name}>{document?.source.name ?? 'Open a SQL file'}</h2>
          <p>{document ? <>T-SQL <span>·</span> {lineCount.toLocaleString()} lines <span>·</span> {document.batches.length} {document.batches.length === 1 ? 'batch' : 'batches'}</> : 'Select or drop a .sql file'}</p>
        </div>
      </div>
      <nav className="workspace-tabs" aria-label="Views">
        {tabs.map(({ id, label, icon: Icon }) => <button key={id} type="button" aria-pressed={tab === id}
          onClick={() => setTab(id)}><Icon size={16} />{label}{id === 'diagnostics' && diagnosticCount > 0 &&
            <small className={syntaxCount ? 'error-count' : ''}>{diagnosticCount}</small>}</button>)}
      </nav>
    </section>

    {pending && <div className="status-banner" role="status">Analyzing {pending}…</div>}
    {error && <div className="status-banner is-error" role="alert"><AlertCircle size={16} />{error}
      <button onClick={() => setError(null)}>Dismiss</button></div>}

    {document ? <main className="workspace">
      <Statements key={document.source.name + ':' + document.source.text.length} document={document} statements={statements} relations={relations}
        selectedId={selectedStatement} onSelect={select} />

      <section className={`workspace-pane pane-${tab}`} aria-label={tabs.find(item => item.id === tab)?.label}>
        {tab === 'flow' && <>
          <div className="pane-heading"><h2>Data flow</h2><p>{relations.size} {relations.size === 1 ? 'relation' : 'relations'}</p>
            <div className="graph-legend" aria-label="Data flow legend">
              <span><i className="legend-source" />Table</span><span><i className="legend-temporary" />Temp</span>
              <span><i className="legend-cte" />CTE</span><span><i className="legend-target" />Target</span>
            </div>
          </div>
          <div className="graph-shell"><Suspense fallback={<div className="pane-message">Loading data flow…</div>}>
            <Flow document={document} statements={statements} selection={selection} onSelect={select} />
          </Suspense></div>
        </>}

        {tab === 'source' && <>
          <div className="pane-heading"><h2>SQL source</h2><p>Read only</p></div>
          <Suspense fallback={<div className="pane-message">Opening source editor…</div>}>
            <SourceEditor source={document.source.text} span={sourceOverride ?? selectedSpan ?? null} onLocate={locate} />
          </Suspense>
        </>}

        {tab === 'diagnostics' && <div className="diagnostics-pane">
          <h2>Diagnostics</h2>
          <section><h3>Syntax <small>{syntaxCount}</small></h3>
            {syntaxCount === 0 && <p>No syntax errors.</p>}
            {document.syntaxDiagnostics.map((item, index) => <button className="diagnostic-row syntax" key={index}
              onClick={() => showSource({ start: item.position, end: item.position })}>
              <b>SQL{item.number} · L{item.position.line}:{item.position.column}</b><span>{item.message}</span></button>)}
          </section>
          <section><h3>Analysis coverage <small>{document.analysisDiagnostics.length}</small></h3>
            {syntaxCount > 0 ? <p>Resolve syntax errors to analyze table access.</p>
              : document.analysisDiagnostics.length === 0 && <p>No analysis diagnostics for this input.</p>}
            {document.analysisDiagnostics.map((item, index) => <button className="diagnostic-row" key={index}
              onClick={() => { select({ kind: 'statement', id: item.statementId, span: item.span }); showSource(item.span); }}>
              <b>{item.kind.replace(/([A-Z])/g, ' $1')} {item.span && `· L${item.span.start.line}`}</b><span>{item.message}</span></button>)}
          </section>
        </div>}
      </section>

      <Inspector document={document} statements={statements} relations={relations} accesses={accesses} selection={selection}
        span={selectedSpan ?? null} onSelect={select} onShowSource={showSource} />
    </main> : <main className="initial-view"><FileCode2 size={40} /><h2>{pending ? 'Opening SQL Explorer' : 'Open a SQL file'}</h2>
      <p>{pending ? 'Preparing the local workspace.' : 'Choose a file or drop it onto this window.'}</p></main>}
  </div>;
}
