import { useEffect, useMemo, useRef } from 'react';
import * as monaco from 'monaco-editor/esm/vs/editor/editor.api.js';
import 'monaco-editor/esm/vs/basic-languages/sql/sql.contribution.js';
import EditorWorker from 'monaco-editor/esm/vs/editor/editor.worker.js?worker';
import type { Span } from './model';

globalThis.MonacoEnvironment = { getWorker: () => new EditorWorker() };

monaco.editor.defineTheme('sql-explorer', {
  base: 'vs-dark', inherit: true,
  rules: [
    { token: 'keyword', foreground: 'ECCA83' },
    { token: 'comment', foreground: '8DA799' },
    { token: 'string', foreground: 'A8D4B1' },
  ],
  colors: {
    'editor.background': '#192724', 'editor.foreground': '#ecede0', 'editorLineNumber.foreground': '#8ca096',
    'editorLineNumber.activeForeground': '#ebcd8a', 'editor.selectionBackground': '#526a58',
    'editorCursor.foreground': '#ebcd8a', 'editor.lineHighlightBackground': '#21342e',
  },
});

export default function SourceEditor({ source, span, onLocate }: {
  source: string;
  span: Span | null;
  onLocate: (offset: number) => void;
}) {
  const container = useRef<HTMLDivElement>(null);
  const editor = useRef<monaco.editor.IStandaloneCodeEditor | null>(null);
  const decorations = useRef<monaco.editor.IEditorDecorationsCollection | null>(null);
  const locate = useRef(onLocate);
  locate.current = onLocate;
  const lineStarts = useMemo(() => [0, ...Array.from(source.matchAll(/\r\n|\r|\n/g),
    match => match.index! + match[0].length)], [source]);

  useEffect(() => {
    const model = monaco.editor.createModel(source, 'sql');
    const instance = monaco.editor.create(container.current!, {
      model, theme: 'sql-explorer', readOnly: true, domReadOnly: true, ariaLabel: 'Read-only SQL source',
      automaticLayout: true, minimap: { enabled: false }, scrollBeyondLastLine: false, renderWhitespace: 'selection',
      fontFamily: 'IBM Plex Mono, Consolas, monospace', fontSize: 13, lineHeight: 23,
      padding: { top: 12, bottom: 15 }, glyphMargin: false, folding: false, links: false, wordWrap: 'off',
    });
    editor.current = instance;
    decorations.current = instance.createDecorationsCollection();
    const pointer = instance.onMouseUp(event => {
      const position = event.target.position;
      if (position && instance.getSelection()?.isEmpty()) {
        locate.current(lineStarts[position.lineNumber - 1] + position.column - 1);
      }
    });

    return () => {
      pointer.dispose();
      instance.dispose();
      model.dispose();
      editor.current = null;
      decorations.current = null;
    };
  }, [source, lineStarts]);

  useEffect(() => {
    const instance = editor.current;
    const model = instance?.getModel();
    if (!instance || !model || !decorations.current) return;
    if (!span) {
      decorations.current.clear();
      return;
    }
    const start = model.validatePosition({ lineNumber: span.start.line, column: span.start.column });
    const end = model.validatePosition({ lineNumber: span.end.line, column: span.end.column });
    const endLine = end.column === 1 && end.lineNumber > start.lineNumber ? end.lineNumber - 1 : end.lineNumber;
    decorations.current.set([
      { range: new monaco.Range(start.lineNumber, 1, endLine, 1), options: { className: 'source-highlight-line', isWholeLine: true } },
      { range: monaco.Range.fromPositions(start, end), options: { inlineClassName: 'source-highlight-text' } },
    ]);
    instance.revealLineInCenterIfOutsideViewport(start.lineNumber);
  }, [source, span]);

  return <div className="source-editor" ref={container} />;
}
