import { useEffect, useMemo, useState } from 'react';
import { Background, BackgroundVariant, Controls, Handle, MarkerType, Position, ReactFlow,
  type Edge, type Node, type NodeProps } from '@xyflow/react';
import ELK from 'elkjs/lib/elk-api.js';
import ElkWorker from 'elkjs/lib/elk-worker.min.js?worker';
import { Braces, Database, Layers3, Workflow } from 'lucide-react';
import '@xyflow/react/dist/style.css';
import { type AnalysisDocument, type Selection, type Statement, lineRange, relationRole, statementName } from './model';

type DiagramNode = Node<{
  title: string;
  caption: string;
  variant: string;
  selection: Selection;
}, 'diagram'>;
type DiagramEdge = Edge<{ accesses: number[] }>;
type Diagram = { nodes: DiagramNode[]; edges: DiagramEdge[] };

const roleClass: Record<string, string> = {
  'Temp table': 'temporary', CTE: 'cte', 'Target table': 'target', 'Read / write table': 'target',
};

function nodeWidth(title: string) {
  return Math.min(240, Math.max(144, 44 + title.length * 8));
}

function FlowNode({ data }: NodeProps<DiagramNode>) {
  const Icon = data.variant === 'operation' ? Braces : data.variant === 'cte' ? Workflow
    : data.variant === 'temporary' ? Layers3 : Database;
  return <div className={`diagram-node diagram-${data.variant}`} style={{ width: nodeWidth(data.title) }}>
    <Handle type="target" position={Position.Left} isConnectable={false} />
    <Icon size={17} aria-hidden="true" />
    <div className="diagram-text"><small>{data.caption}</small><strong title={data.title}>{data.title}</strong></div>
    <Handle type="source" position={Position.Right} isConnectable={false} />
  </div>;
}

const nodeTypes = { diagram: FlowNode };

function buildDiagram(document: AnalysisDocument, statements: Map<number, Statement>): Diagram {
  const nodes = new Map<string, DiagramNode>();
  const edges = new Map<string, DiagramEdge>();
  const relations = new Map(document.relations.map(relation => [relation.id, relation]));
  const accessById = new Map(document.accesses.map(access => [access.id, access]));
  const recursive = new Set(document.dependencies.filter(edge => edge.kind === 'recursiveReference').map(edge => edge.toAccessId));
  const operationByOutput = new Map<number, string>();
  const operationsByInput = new Map<number, Set<string>>();

  for (const relation of document.relations) {
    const caption = relationRole(relation, document.accesses);
    const id = `relation-${relation.id}`;
    nodes.set(id, { id, type: 'diagram', position: { x: 0, y: 0 },
      data: { title: relation.name, caption, variant: roleClass[caption] ?? 'source', selection: { kind: 'relation', id: relation.id } } });
  }

  function operation(statementId: number, cteId?: number) {
    const id = cteId ? `statement-${statementId}-cte-${cteId}` : `statement-${statementId}`;
    if (!nodes.has(id)) {
      const statement = statements.get(statementId)!;
      const kind = statementName(statement);
      const into = kind === 'SELECT' && document.accesses.some(access => access.statementId === statementId && access.kind === 'write'
        && relations.get(access.relationId)?.kind !== 'cte');
      nodes.set(id, { id, type: 'diagram', position: { x: 0, y: 0 }, data: {
        title: cteId ? 'CTE definition' : into ? 'SELECT INTO' : kind,
        caption: lineRange(statement.span), variant: 'operation', selection: { kind: 'statement', id: statementId },
      } });
    }
    return id;
  }

  function connect(source: string, target: string, accessId: number) {
    const id = `${source}:${target}`;
    const existing = edges.get(id);
    if (existing) {
      existing.data!.accesses.push(accessId);
      return;
    }
    const isRecursive = recursive.has(accessId);
    const color = isRecursive ? '#846293' : '#71887e';
    edges.set(id, { id, source, target, type: 'smoothstep', data: { accesses: [accessId] },
      style: { stroke: color, strokeWidth: 1.7, strokeDasharray: isRecursive ? '5 4' : undefined },
      markerEnd: { type: MarkerType.ArrowClosed, width: 16, height: 16, color },
      ariaLabel: `Inspect ${isRecursive ? 'recursive reference' : 'table access'}` });
  }

  for (const access of document.accesses) {
    if (access.kind !== 'write') continue;
    const cte = relations.get(access.relationId)?.kind === 'cte' ? access.relationId : undefined;
    const node = operation(access.statementId, cte);
    operationByOutput.set(access.id, node);
    connect(node, `relation-${access.relationId}`, access.id);
  }

  for (const edge of document.dependencies) {
    if (edge.kind !== 'inputToOutput' || !accessById.has(edge.fromAccessId)) continue;
    const target = operationByOutput.get(edge.toAccessId);
    if (!target) continue;
    const targets = operationsByInput.get(edge.fromAccessId) ?? new Set<string>();
    targets.add(target);
    operationsByInput.set(edge.fromAccessId, targets);
  }

  for (const access of document.accesses) {
    if (access.kind !== 'read') continue;
    const targets = operationsByInput.get(access.id) ?? [operation(access.statementId)];
    for (const target of targets) connect(`relation-${access.relationId}`, target, access.id);
  }

  return { nodes: [...nodes.values()], edges: [...edges.values()] };
}

export default function Flow({ document, statements, selection, onSelect }: {
  document: AnalysisDocument;
  statements: Map<number, Statement>;
  selection: Selection | null;
  onSelect: (value: Selection) => void;
}) {
  const diagram = useMemo(() => buildDiagram(document, statements), [document, statements]);
  const [layout, setLayout] = useState<{ diagram: Diagram; positions: Map<string, { x: number; y: number }> }>();

  useEffect(() => {
    let active = true;
    let complete = false;
    const worker = new ElkWorker();
    const elk = new ELK({ workerFactory: () => worker });
    const present = (positions: Map<string, { x: number; y: number }>) => {
      if (!active || complete) return;
      complete = true;
      clearTimeout(deadline);
      setLayout({ diagram, positions });
    };
    const fallback = () => present(new Map(diagram.nodes.map((node, index) =>
      [node.id, { x: (index % 4) * 280, y: Math.floor(index / 4) * 94 }])));
    const deadline = setTimeout(fallback, 10_000);
    worker.addEventListener('error', fallback);
    const place = elk.layout({ id: 'flow', layoutOptions: {
      'elk.algorithm': 'layered', 'elk.direction': 'RIGHT', 'elk.spacing.nodeNode': '34',
      'elk.layered.spacing.nodeNodeBetweenLayers': '44',
    }, children: diagram.nodes.map(node => ({ id: node.id, width: nodeWidth(node.data.title), height: 57 })),
    edges: diagram.edges.map(edge => ({ id: edge.id, sources: [edge.source], targets: [edge.target] })) });
    place.then(result => present(new Map(result.children?.map(node =>
      [node.id, { x: node.x ?? 0, y: node.y ?? 0 }])))).catch(fallback);
    return () => {
      active = false;
      clearTimeout(deadline);
      worker.removeEventListener('error', fallback);
      elk.terminateWorker();
    };
  }, [diagram]);

  const activeNodes = new Set<string>();
  const evidence = new Set(selection?.kind === 'access' ? selection.ids : []);
  if (selection?.kind === 'relation') activeNodes.add(`relation-${selection.id}`);
  if (selection?.kind === 'statement') {
    for (const node of diagram.nodes) {
      if (node.data.selection.kind === 'statement' && node.data.selection.id === selection.id) activeNodes.add(node.id);
    }
  }

  if (!diagram.nodes.length) {
    return <div className="pane-message"><Workflow size={28} /><h2>No table flow</h2><p>Open a statement or view the SQL source.</p></div>;
  }
  if (layout?.diagram !== diagram) return <div className="pane-message" role="status">Laying out data flow…</div>;

  return <ReactFlow
    nodes={diagram.nodes.map(node => ({ ...node, position: layout.positions.get(node.id) ?? node.position,
      selected: activeNodes.has(node.id), ariaLabel: `${node.data.title}, ${node.data.caption}` }))}
    edges={diagram.edges.map(edge => ({ ...edge,
      selected: edge.data?.accesses.some(access => evidence.has(access)),
    }))}
    nodeTypes={nodeTypes}
    nodesDraggable={false} nodesConnectable={false} edgesReconnectable={false}
    onNodeClick={(_, node) => onSelect(node.data.selection)}
    onEdgeClick={(_, edge) => onSelect({ kind: 'access', ids: edge.data!.accesses })}
    onKeyDown={event => {
      if (event.key !== 'Enter' && event.key !== ' ') return;
      const element = (event.target as HTMLElement).closest<HTMLElement>('[data-id]');
      const node = diagram.nodes.find(item => item.id === element?.dataset.id);
      const edge = diagram.edges.find(item => item.id === element?.dataset.id);
      if (node) onSelect(node.data.selection);
      if (edge) onSelect({ kind: 'access', ids: edge.data!.accesses });
    }}
    fitView fitViewOptions={{ padding: 0.12, maxZoom: 1.2 }} minZoom={0.08} maxZoom={2.5}
    panOnDrag zoomOnScroll colorMode="light" proOptions={{ hideAttribution: true }}>
    <Background variant={BackgroundVariant.Dots} gap={22} size={1.15} color="#cad3c7" />
    <Controls showInteractive={false} position="bottom-left" />
  </ReactFlow>;
}
