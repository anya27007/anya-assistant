// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { api, element } = A;

    function block(tag, style, ...children) {
        const node = element(tag);
        node.className = style;
        node.append(...children);
        return node;
    }

    function button(text, click, style) {
        const node = element('button', text);
        node.className = style || (click ? 'outline' : 'pink');
        node.type = click ? 'button' : 'submit';
        node.onclick = click || null;
        return node;
    }

    function create(tool) {
        const fields = block('div', 'command-fields');
        const read = A.editArguments(fields, tool, {});
        fields.querySelectorAll('label').forEach(label => label.classList.add('field'));
        const run = button('Выполнить');
        let controller;
        const cancel = button('Остановить', () => controller?.abort());
        cancel.hidden = true;
        const status = element('p');
        status.setAttribute('role', 'status');
        const result = element('textarea');
        result.setAttribute('aria-label', 'Результат выполнения');
        result.readOnly = result.hidden = true;
        result.rows = 6;
        const form = block('form', 'command-step', element('small', tool.description), fields,
            block('div', 'actions', cancel, run), status, result);
        form.onsubmit = async event => {
            event.preventDefault();
            if (controller) return;
            result.hidden = true;
            try {
                const args = read();
                A.checkDepth(args);
                controller = new AbortController();
                run.disabled = fields.inert = true;
                cancel.hidden = false;
                status.textContent = 'Выполнение…';
                const response = await api('toolRun', {
                    name: tool.name,
                    arguments: JSON.stringify(args)
                }, controller.signal);
                const executed = response.status === 'Executed';
                status.textContent = executed ? 'Выполнено' : response.detail;
                result.value = executed ? response.detail : '';
                result.hidden = !result.value;
                if (executed) await A.refresh();
            } catch (error) {
                status.textContent = error.message;
            } finally {
                controller = null;
                cancel.hidden = true;
                fields.inert = run.disabled = false;
            }
        };
        return form;
    }

    A.toolRunner = { create };
})();
