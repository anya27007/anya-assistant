{
    const editor = $('#commandEditor');
    const form = $('#commandForm');
    const opener = $('#commandSettings');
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

    function option(value, text) {
        const node = element('option', text);
        node.value = value;
        return node;
    }

    function button(text, title, action) {
        const node = element('button', text);
        node.type = 'button';
        node.title = title;
        node.setAttribute('aria-label', title);
        node.onclick = action;
        return node;
    }

    function jsonObject(text) {
        const value = JSON.parse(text);
        if (!value || Array.isArray(value) || typeof value !== 'object')
            throw Error('Аргументы инструмента должны быть объектом JSON.');
        return value;
    }

    function decodeActions(actions) {
        return actions.map(action => ({ ...action, arguments: JSON.parse(action.arguments) }));
    }

    function checkDepth(value, depth = 0) {
        if (!value || typeof value !== 'object') return;
        if (depth >= 16) throw Error('Аргументы содержат слишком много вложенных уровней.');
        for (const child of Object.values(value)) checkDepth(child, depth + 1);
    }

    function field(name, schema, value, required) {
        const label = element('label', schema.title || name);
        let input, read;
        if (Array.isArray(schema.enum)) {
            input = element('select');
            input.append(option('', required ? 'Выберите значение' : 'По умолчанию'));
            schema.enum.forEach((choice, index) => input.append(option(index, String(choice))));
            const selected = schema.enum.findIndex(choice => JSON.stringify(choice) === JSON.stringify(value));
            input.value = selected < 0 ? '' : selected;
            read = () => schema.enum[input.value === '' ? -1 : Number(input.value)];
        } else if (schema.type === 'boolean') {
            input = element('select');
            input.append(option('', required ? 'Выберите значение' : 'По умолчанию'), option('true', 'Да'), option('false', 'Нет'));
            input.value = value === undefined ? '' : String(value);
            read = () => input.value === '' ? undefined : input.value === 'true';
        } else if (schema.type === 'integer' || schema.type === 'number') {
            input = element('input');
            input.type = 'number';
            input.step = schema.type === 'integer' ? '1' : 'any';
            if (Number.isFinite(schema.minimum)) input.min = schema.minimum;
            if (Number.isFinite(schema.maximum)) input.max = schema.maximum;
            input.value = value ?? '';
            read = () => input.value === '' ? undefined : input.valueAsNumber;
        } else if (schema.type === 'string') {
            input = element(schema.maxLength <= 240 ? 'input' : 'textarea');
            if (input.tagName === 'TEXTAREA') input.rows = 2;
            if (Number.isInteger(schema.maxLength) && schema.maxLength >= 0) input.maxLength = schema.maxLength;
            if (Number.isInteger(schema.minLength) && schema.minLength >= 0) input.minLength = schema.minLength;
            input.value = value ?? '';
            read = () => input.value === '' && value !== '' && !required ? undefined : input.value;
        } else {
            input = element('textarea');
            input.rows = 2;
            input.placeholder = 'Значение JSON';
            input.value = value === undefined ? '' : JSON.stringify(value);
            read = () => input.value.trim() ? JSON.parse(input.value) : undefined;
        }
        if (schema.default !== undefined && input.tagName !== 'SELECT')
            input.placeholder ||= String(schema.default);
        input.required = required && !(schema.type === 'string' && schema.minLength === 0);
        label.append(input);
        if (schema.description) label.append(element('small', schema.description));
        return { label, read };
    }

    function editArguments(container, tool, args) {
        container.replaceChildren();
        let schema;
        try { schema = JSON.parse(tool?.parametersJsonSchema || '{}'); } catch { schema = {}; }
        if (!schema?.properties || typeof schema.properties !== 'object' || Array.isArray(schema.properties)) {
            const input = element('textarea');
            input.rows = 3;
            input.value = JSON.stringify(args, null, 2);
            const label = element('label', 'Аргументы JSON');
            label.append(input);
            container.append(label);
            return () => jsonObject(input.value);
        }

        const fields = Object.entries(schema.properties).map(([name, spec]) => {
            const { label, read } = field(name, spec || {}, args[name], schema.required?.includes?.(name));
            container.append(label);
            return [name, read];
        });
        const extra = Object.entries(args).filter(([name]) => !Object.hasOwn(schema.properties, name));
        return () => Object.fromEntries([...extra, ...fields.map(([name, read]) => [name, read()])]
            .filter(([, value]) => value !== undefined));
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

    opener.onclick = async () => {
        if (offline || !state || controller || recording || dlg.open || editor.open) return;
        loop(false);
        opener.disabled = true;
        try {
            const reply = await api('commandList', {});
            tools = new Map(reply.tools.map(tool => [tool.name, tool]));
            bindings = reply.commands.map(binding => ({ ...binding, actions: decodeActions(binding.actions) }));
            refreshList();
            selectBinding(bindings[0]);
            editor.showModal();
        } catch (error) { notify(error.message); }
        finally { opener.disabled = false; }
    };

    list.onchange = () => selectBinding(bindings.find(binding => binding.phrase === list.value));
    $('#newCommand').onclick = () => { selectBinding(); phrase.focus(); };
    add.onclick = () => addStep().focus();
    $('#closeCommandEditor').onclick = () => editor.close();
    editor.oncancel = event => { if (busy) event.preventDefault(); };
    form.onsubmit = async event => {
        event.preventDefault();
        try {
            const actions = [...steps.children].map(row => readers.get(row)());
            const names = phrase.value.split(/\r?\n/).map(line => line.trim()).filter(Boolean);
            if (names.some(name => name.length > 512)) throw Error('Каждая фраза должна быть не длиннее 512 символов.');
            const payload = { originalPhrase: original, phrase: names[0], aliases: names.slice(1), actions };
            if (!payload.phrase) throw Error('Введите фразу запуска.');
            const envelope = JSON.stringify({ ...payload, channel, type: 'commandSave', id: 2147483647 });
            if (new TextEncoder().encode(envelope).length > 16384) throw Error('Аргументы команды слишком длинные.');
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
}
