// SPDX-License-Identifier: GPL-3.0-or-later

window.Anya = {};
(() => {
    'use strict';

    const $ = selector => document.querySelector(selector);
    const dlg = $('#dialog');
    const asset = name => new URL('../assets/icons/' + name + '.svg', source).href;
    const source = document.currentScript.src;

    function element(tag, text) {
        const node = document.createElement(tag);
        node.textContent = text;
        return node;
    }

    function picture(name) {
        const img = document.createElement('img');
        img.src = asset(name);
        img.alt = '';
        return img;
    }

    function action(name, title, handle) {
        const b = element('button', '');
        b.title = title;
        b.setAttribute('aria-label', title);
        b.append(picture(name));
        b.onclick = handle;
        return b;
    }

    function notify(text) {
        const output = $('output');
        output.textContent = text;
        output.hidden = false;
        clearTimeout(notify.timeout);
        notify.timeout = setTimeout(() => output.hidden = true, 3200);
    }

    async function copy(text) {
        try {
            await navigator.clipboard.writeText(text);
            notify('Скопировано');
        } catch {
            await dialog('Скопируйте текст', text, [], null);
        }
    }

    function dialog(title, text, fields = [], submit = 'Сохранить') {
        if (dlg.open) return Promise.resolve(null);
        dlg.returnValue = '';
        $('#dialog h2').textContent = title;
        $('#body').replaceChildren(document.createTextNode(text));
        $('#accept').hidden = !submit;
        $('#accept').textContent = submit;
        const inputs = fields.map(field => {
            const [label, value, max, kind, placeholder] = field;
            let input;
            if (Array.isArray(kind)) {
                input = document.createElement('select');
                for (const option of kind) {
                    const item = document.createElement('option');
                    item.value = option;
                    item.textContent = option;
                    input.append(item);
                }
                input.value = value;
            } else {
                input = document.createElement(max > 100 && kind !== 'input' ? 'textarea' : 'input');
                if (kind === 'password') input.type = 'password';
                input.value = value ?? '';
                input.maxLength = max;
                if (placeholder) input.placeholder = placeholder;
                if (input.tagName === 'TEXTAREA') input.rows = 5;
            }
            const caption = element('label', label);
            caption.append(input);
            $('#body').append(caption);
            return input;
        });
        dlg.showModal();
        return new Promise(resolve => dlg.onclose = () =>
            resolve(dlg.returnValue === 'yes' ? inputs.map(i => i.value.trim()) : null));
    }

    Object.assign(window.Anya, { $, element, asset, picture, action, dialog, notify, copy });
})();
