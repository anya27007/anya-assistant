// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';

    const { element } = window.Anya;

    function mdInline(text, parent) {
        let buffer = '';
        const flush = () => {
            if (buffer) {
                parent.append(document.createTextNode(buffer));
                buffer = '';
            }
        };
        let i = 0;
        while (i < text.length) {
            const ch = text[i];
            if (ch === '\\' && i + 1 < text.length && '*_`~[]()#'.includes(text[i + 1])) {
                buffer += text[i + 1];
                i += 2;
                continue;
            }
            if (ch === '`') {
                const end = text.indexOf('`', i + 1);
                if (end > i) {
                    flush();
                    parent.append(element('code', text.slice(i + 1, end)));
                    i = end + 1;
                    continue;
                }
            }
            if ((ch === '*' || ch === '_') && text[i + 1] === ch) {
                const marker = ch + ch;
                const end = text.indexOf(marker, i + 2);
                if (end > i + 1) {
                    flush();
                    const strong = document.createElement('strong');
                    mdInline(text.slice(i + 2, end), strong);
                    parent.append(strong);
                    i = end + 2;
                    continue;
                }
            }
            if (ch === '~' && text[i + 1] === '~') {
                const end = text.indexOf('~~', i + 2);
                if (end > i + 1) {
                    flush();
                    const del = document.createElement('del');
                    mdInline(text.slice(i + 2, end), del);
                    parent.append(del);
                    i = end + 2;
                    continue;
                }
            }
            if (ch === '*' || ch === '_') {
                const end = text.indexOf(ch, i + 1);
                if (end > i + 1) {
                    flush();
                    const em = document.createElement('em');
                    mdInline(text.slice(i + 1, end), em);
                    parent.append(em);
                    i = end + 1;
                    continue;
                }
            }
            if (ch === '[') {
                const labelEnd = text.indexOf('](', i + 1);
                const urlEnd = labelEnd > 0 ? text.indexOf(')', labelEnd + 2) : -1;
                if (labelEnd > 0 && urlEnd > labelEnd + 2) {
                    const label = text.slice(i + 1, labelEnd);
                    const href = text.slice(labelEnd + 2, urlEnd);
                    flush();
                    if (/^https?:\/\//i.test(href)) {
                        const a = element('a', label);
                        a.href = href;
                        a.title = href;
                        a.target = '_blank';
                        a.rel = 'noopener noreferrer';
                        parent.append(a);
                    } else parent.append(document.createTextNode(label));
                    i = urlEnd + 1;
                    continue;
                }
            }
            buffer += ch;
            i++;
        }
        flush();
    }

    function mdBlockStart(line) {
        const t = line.trim();
        return !t || /^```/.test(t) || /^#{1,6}\s/.test(t) || /^(\-{3,}|\*{3,}|_{3,})$/.test(t) ||
            /^>/.test(t) || /^\s*[-*+]\s+/.test(line) || /^\s*\d+[.)]\s+/.test(line);
    }

    function mdTableRow(line) {
        const t = line.trim();
        if (!t.includes('|')) return null;
        const inner = t.replace(/^\|/, '').replace(/\|$/, '');
        const cells = inner.split('|').map(cell => cell.trim());
        return cells.length >= 2 ? cells : null;
    }

    function mdTableSeparator(line) {
        const cells = mdTableRow(line);
        return !!cells && cells.every(cell => /^:?-{2,}:?$/.test(cell));
    }

    function mdIsTableStart(lines, index) {
        return index + 1 < lines.length && mdTableRow(lines[index]) && mdTableSeparator(lines[index + 1]);
    }

    function mdAppendLines(text, parent) {
        const lines = text.split('\n');
        for (let i = 0; i < lines.length; i++) {
            if (i) parent.append(document.createElement('br'));
            mdInline(lines[i], parent);
        }
    }

    function renderMarkdownInto(target, value) {
        target.replaceChildren();
        const lines = String(value ?? '').replace(/\r\n?/g, '\n').split('\n');
        let i = 0;
        while (i < lines.length) {
            const line = lines[i], trimmed = line.trim();
            if (!trimmed) {
                i++;
                continue;
            }
            if (trimmed.startsWith('```')) {
                i++;
                const code = [];
                while (i < lines.length && !lines[i].trim().startsWith('```')) code.push(lines[i++]);
                if (i < lines.length) i++;
                const pre = document.createElement('pre'), codeEl = document.createElement('code');
                const lang = trimmed.slice(3).trim();
                if (lang) codeEl.dataset.lang = lang;
                codeEl.textContent = code.join('\n');
                pre.append(codeEl);
                target.append(pre);
                continue;
            }
            const heading = line.match(/^(#{1,6})\s+(.*)$/);
            if (heading) {
                const h = document.createElement('h' + heading[1].length);
                mdInline(heading[2], h);
                target.append(h);
                i++;
                continue;
            }
            if (/^([-*_])\1{2,}$/.test(trimmed)) {
                target.append(document.createElement('hr'));
                i++;
                continue;
            }
            if (trimmed.startsWith('>')) {
                const quote = document.createElement('blockquote');
                const parts = [];
                while (i < lines.length && lines[i].trim().startsWith('>')) {
                    parts.push(lines[i].trim().slice(1).trimStart());
                    i++;
                }
                mdAppendLines(parts.join('\n'), quote);
                target.append(quote);
                continue;
            }
            if (/^\s*[-*+]\s+/.test(line)) {
                const list = document.createElement('ul');
                while (i < lines.length && /^\s*[-*+]\s+/.test(lines[i])) {
                    const item = document.createElement('li');
                    mdInline(lines[i].replace(/^\s*[-*+]\s+/, ''), item);
                    list.append(item);
                    i++;
                }
                target.append(list);
                continue;
            }
            if (/^\s*\d+[.)]\s+/.test(line)) {
                const list = document.createElement('ol'), start = parseInt(line.trim(), 10);
                if (Number.isFinite(start) && start !== 1) list.start = start;
                while (i < lines.length && /^\s*\d+[.)]\s+/.test(lines[i])) {
                    const item = document.createElement('li');
                    mdInline(lines[i].replace(/^\s*\d+[.)]\s+/, ''), item);
                    list.append(item);
                    i++;
                }
                target.append(list);
                continue;
            }
            if (mdIsTableStart(lines, i)) {
                const headers = mdTableRow(lines[i]);
                i += 2;
                const wrap = document.createElement('div');
                wrap.className = 'md-table-wrap';
                const table = document.createElement('table');
                const thead = document.createElement('thead'), headRow = document.createElement('tr');
                for (const cell of headers) {
                    const th = document.createElement('th');
                    mdInline(cell, th);
                    headRow.append(th);
                }
                thead.append(headRow);
                table.append(thead);
                const tbody = document.createElement('tbody');
                while (i < lines.length && lines[i].trim() && lines[i].includes('|') && !mdBlockStart(lines[i])) {
                    const cells = mdTableRow(lines[i]);
                    if (!cells) break;
                    const row = document.createElement('tr');
                    for (let col = 0; col < headers.length; col++) {
                        const td = document.createElement('td');
                        mdInline(cells[col] ?? '', td);
                        row.append(td);
                    }
                    tbody.append(row);
                    i++;
                }
                table.append(tbody);
                wrap.append(table);
                target.append(wrap);
                continue;
            }
            const paragraph = document.createElement('p'), paraLines = [line];
            i++;
            while (i < lines.length && !mdBlockStart(lines[i]) && !mdIsTableStart(lines, i)) paraLines.push(lines[i++]);
            mdAppendLines(paraLines.join('\n'), paragraph);
            target.append(paragraph);
        }
    }

    function markdownText(value) {
        const rendered = document.createElement('div');
        renderMarkdownInto(rendered, value);
        for (const br of rendered.querySelectorAll('br')) br.replaceWith('\n');
        for (const cell of rendered.querySelectorAll('th,td')) cell.append(' ');
        for (const block of rendered.querySelectorAll('li,p,pre,blockquote,tr,h1,h2,h3,h4,h5,h6')) block.append('\n');
        return rendered.textContent.trim();
    }

    Object.assign(window.Anya, { renderMarkdownInto, markdownText });
})();
