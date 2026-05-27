window.smiffMonaco = (() => {
    let monacoReadyPromise = null;
    const editors = new Map();

    function ensureMonaco() {
        if (monacoReadyPromise) return monacoReadyPromise;
        monacoReadyPromise = new Promise((resolve) => {
            require.config({ paths: { vs: 'https://cdn.jsdelivr.net/npm/monaco-editor@0.45.0/min/vs' }});
            require(['vs/editor/editor.main'], () => resolve(window.monaco));
        });
        return monacoReadyPromise;
    }

    async function fetchBlob(ref, path) {
        if (!ref || !path) return '';
        const resp = await fetch(`/api/blob?ref=${encodeURIComponent(ref)}&path=${encodeURIComponent(path)}`);
        if (!resp.ok) return '';
        return await resp.text();
    }

    function languageFor(path) {
        if (!path) return 'plaintext';
        const ext = path.split('.').pop().toLowerCase();
        const map = { 'cs': 'csharp', 'js': 'javascript', 'ts': 'typescript',
            'go': 'go', 'py': 'python', 'rb': 'ruby', 'rs': 'rust', 'java': 'java',
            'kt': 'kotlin', 'md': 'markdown', 'json': 'json', 'yml': 'yaml',
            'yaml': 'yaml', 'sh': 'shell', 'html': 'html', 'css': 'css',
            'razor': 'razor' };
        return map[ext] || 'plaintext';
    }

    async function renderDiff(elementId, leftRef, leftPath, rightRef, rightPath) {
        const monaco = await ensureMonaco();
        const host = document.getElementById(elementId);
        if (!host) return;
        const [leftContent, rightContent] = await Promise.all([
            fetchBlob(leftRef, leftPath),
            fetchBlob(rightRef, rightPath),
        ]);
        const lang = languageFor(rightPath || leftPath);
        const editor = monaco.editor.createDiffEditor(host, {
            readOnly: true, automaticLayout: true, renderSideBySide: true,
            originalEditable: false, fontSize: 12,
            // We load the whole file on each side; collapse the unchanged
            // regions so the change block opens on the actual hunk instead
            // of the (unchanged) top of the file.
            hideUnchangedRegions: { enabled: true, contextLineCount: 3, minimumLineCount: 3 },
        });
        editor.setModel({
            original: monaco.editor.createModel(leftContent, lang),
            modified: monaco.editor.createModel(rightContent, lang),
        });
        editors.set(elementId, editor);
    }

    async function renderSingle(elementId, ref, path, side) {
        const monaco = await ensureMonaco();
        const host = document.getElementById(elementId);
        if (!host) return;
        const content = await fetchBlob(ref, path);
        const lang = languageFor(path);
        const editor = monaco.editor.create(host, {
            value: content, language: lang, readOnly: true,
            automaticLayout: true, fontSize: 12,
        });
        host.dataset.side = side;
        editors.set(elementId, editor);
    }

    function dispose(elementId) {
        const e = editors.get(elementId);
        if (e) { e.dispose(); editors.delete(elementId); }
    }

    return { renderDiff, renderSingle, dispose };
})();
