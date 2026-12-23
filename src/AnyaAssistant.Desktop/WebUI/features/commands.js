// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';

    const { $, api, element, dialog, option, editArguments, checkDepth } = window.Anya;
    const form = $('#commandForm');
    let loaded = false;
    const list = $('#commandList');
    const phrase = $('#commandPhrase');
    const steps = $('#commandSteps');
    const add = $('#addCommandStep');
    const remove = $('#removeCommand');
    const status = $('#commandStatus');
    const maxSteps = 4;
    const readers = new WeakMap();
    let tools = new Map(), bindings = [], original = '', busy = false;

    function showStatus(text = '', error = false) {
        status.textContent = text;
        status.dataset.error = error;
    }

    function button(text, title, action) {
        const node = element('button', text);
        node.type = 'button';
        node.title = title;
        node.setAttribute('aria-label', title);
        node.onclick = action;
        return node;
    }

    function decodeActions(actions) {
        return actions.map(action => ({ ...action, arguments: JSON.parse(action.arguments) }));
    }

    function numberSteps() {
        const rows = [...steps.children];
        rows.forEach((row, index) => {
            row.querySelector('legend').textContent = 'Действие ' + (index + 1);
            const [up, down, discard] = row.querySelectorAll('button');
            up.disabled = index === 0;
            down.disabled = index === rows.length - 1;
            discard.disabled = rows.length === 1;
        });
        add.disabled = busy || rows.length >= maxSteps || tools.size === 0;
        $('#saveCommand').disabled = busy || rows.length === 0;
    }

    function addStep(action = {}) {
        const row = element('fieldset');
        row.className = 'command-step';
        const header = element('div');
        header.className = 'command-step-header';
        const select = element('select');
        select.setAttribute('aria-label', 'Инструмент плагина');
        select.required = true;
        select.append(option('', 'Выберите инструмент плагина'));
        for (const name of tools.keys()) select.append(option(name, name));
        if (action.toolName && !tools.has(action.toolName))
            select.append(option(action.toolName, action.toolName + ' · плагин недоступен'));
        select.value = action.toolName || '';
        header.append(select,
            button('↑', 'Переместить действие вверх', () => { row.previousElementSibling.before(row); numberSteps(); }),
            button('↓', 'Переместить действие вниз', () => { row.nextElementSibling.after(row); numberSteps(); }),
            button('×', 'Убрать действие', () => { row.remove(); numberSteps(); }));
        const details = element('p');
        const fields = element('div');
        fields.className = 'command-fields';
        const open = element('input');
        open.type = 'checkbox';
        const openLabel = element('label');
        openLabel.append(open, ' Открыть найденный сайт');
        row.append(element('legend'), header, details, fields, openLabel);

        let read = () => ({});
        function choose(args, openFoundSite = false) {
            const tool = tools.get(select.value);
            details.textContent = tool?.description || (select.value ? 'Инструмент недоступен. Выберите другой или включите плагин.' : '');
            details.hidden = !details.textContent;
            read = select.value ? editArguments(fields, tool, args) : () => ({});
            if (!select.value) fields.replaceChildren();
            openLabel.hidden = select.value !== 'web.find_site';
            open.checked = !openLabel.hidden && openFoundSite;
        }

        select.onchange = () => choose({});
        choose(action.arguments || {}, action.openFoundSite);
        readers.set(row, () => {
            if (!tools.has(select.value)) throw Error('Выберите доступный инструмент для каждого действия.');
            const args = read();
            checkDepth(args);
            return { toolName: select.value, arguments: JSON.stringify(args), openFoundSite: open.checked };
        });
        steps.append(row);
        numberSteps();
        return select;
    }

    function selectBinding(binding) {
        original = binding?.phrase || '';
        phrase.value = binding ? [original, ...binding.aliases].join('\n') : '';
        list.value = original;
        steps.replaceChildren();
        remove.hidden = !binding;
        for (const action of binding?.actions || []) addStep(action);
        if (!steps.children.length && tools.size) addStep();
        numberSteps();
        showStatus(tools.size ? '' : 'Нет загруженных инструментов. Проверьте плагины.');
    }

    function refreshList() {
        list.replaceChildren(...bindings.map(binding => {
            const names = [binding.phrase, ...binding.aliases].join(' / ');
            const item = option(binding.phrase, names);
            item.title = names;
            return item;
        }));
        list.disabled = busy || bindings.length === 0;
    }

    function setBusy(value) {
        busy = value;
        form.inert = value;
        list.disabled = value || bindings.length === 0;
        $('#newCommand').disabled = value;
        numberSteps();
    }

    async function load(force = false) {
        if (loaded && !force) return;
        setBusy(true);
        try {
            const reply = await api('commandList');
            tools = new Map(reply.tools.map(tool => [tool.name, tool]));
            bindings = reply.commands.map(binding => ({ ...binding, actions: decodeActions(binding.actions) }));
            refreshList();
            selectBinding(bindings.find(binding => binding.phrase === original) || bindings[0]);
            loaded = true;
        } catch (error) { showStatus(error.message, true); }
        finally { setBusy(false); }
    }
    window.Anya.commands = { load, invalidate: () => { loaded = false; } };
    $('#reloadCommands').onclick = () => load(true);
    list.onchange = () => selectBinding(bindings.find(binding => binding.phrase === list.value));
    $('#newCommand').onclick = () => { selectBinding(); phrase.focus(); };
    add.onclick = () => addStep().focus();
    form.onsubmit = async event => {
        event.preventDefault();
        try {
            const actions = [...steps.children].map(row => readers.get(row)());
            const names = phrase.value.split(/\r?\n/).map(line => line.trim()).filter(Boolean);
            if (names.some(name => name.length > 512)) throw Error('Каждая фраза должна быть не длиннее 512 символов.');
            const payload = { originalPhrase: original, phrase: names[0], aliases: names.slice(1), actions };
            if (!payload.phrase) throw Error('Введите фразу запуска.');
            setBusy(true);
            const saved = await api('commandSave', payload);
            const binding = { phrase: payload.phrase, aliases: payload.aliases, actions: decodeActions(actions) };
            const index = bindings.findIndex(item => item.phrase === original);
            if (index < 0) bindings.push(binding);
            else bindings[index] = binding;
            refreshList();
            selectBinding(binding);
            showStatus(saved.text);
        } catch (error) { showStatus(error.message, true); }
        finally { setBusy(false); }
    };
    remove.onclick = async () => {
        const target = original;
        const binding = bindings.find(item => item.phrase === target);
        if (!binding || !await dialog('Удалить команду и все её фразы?', [target, ...binding.aliases].join('\n'), [], 'Удалить')) return;
        setBusy(true);
        try {
            const reply = await api('commandRemove', { phrase: target });
            bindings = bindings.filter(binding => binding.phrase !== target);
            refreshList();
            selectBinding(bindings[0]);
            showStatus(reply.text);
        } catch (error) { showStatus(error.message, true); }
        finally { setBusy(false); }
    };

})();
