// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';

    const { element } = window.Anya;

    function option(value, text) {
        const node = element('option', text);
        node.value = value;
        return node;
    }

    function jsonObject(text) {
        const value = JSON.parse(text);
        if (!value || Array.isArray(value) || typeof value !== 'object')
            throw Error('Аргументы инструмента должны быть объектом JSON.');
        return value;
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
        try {
            schema = JSON.parse(tool?.parametersJsonSchema || '{}');
        } catch {
            schema = {};
        }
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

    Object.assign(window.Anya, { option, editArguments, checkDepth });
})();
