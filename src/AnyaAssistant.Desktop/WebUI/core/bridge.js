// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const channel = A.$('meta[name=channel]').content;
    const offline = typeof window.external?.receiveMessage !== 'function';
    const requests = new Map();
    let sequence = 0;
    const nextId = () => ++sequence;

    function post(type, id, fields = {}) {
        const json = JSON.stringify({ ...fields, channel, type, id });
        if (new TextEncoder().encode(json).length > 16384)
            throw Error('Запрос слишком длинный. Сократите текст или аргументы.');
        window.external.sendMessage(json);
    }

    if (!offline) window.external.receiveMessage(raw => {
        const {id, type, data} = JSON.parse(raw);
        if (type === 'desktopAction' && id === 0) return A.shortcuts?.action(data);
        const request = requests.get(id);
        if (!request) return;
        if (type === 'reply' || type === 'error') {
            requests.delete(id);
            if (request.confirming) A.$('#dialog').close();
            if (type === 'error') request.reject(Error(data));
            else request.resolve(data);
        } else if (type === 'confirm') {
            request.confirming = true;
            A.dialog('Подтвердите действие', data.prompt, [], 'Разрешить').then(result => {
                request.confirming = false;
                if (requests.has(id)) post('decision', id, { key:data.key, allow:!!result });
            });
        } else request.event(type, data);
    });

    function api(type, fields = {}, signal, event = () => {}, id = nextId()) {
        if (offline) return Promise.reject(Error('Для этой команды откройте Anya Assistant Desktop.'));
        return new Promise((resolve,reject) => {
            signal?.throwIfAborted();
            requests.set(id, {resolve, reject, event});
            signal?.addEventListener('abort', () => {
                if (requests.has(id)) post('cancel', id);
            }, { once:true });
            try { post(type, id, fields); }
            catch (error) { requests.delete(id); reject(error); }
        });
    }

    // Содержимое ответов не должно менять документ с активным каналом Desktop.
    for (const name of ['dragover','drop']) document.addEventListener(name, e => e.preventDefault());
    document.addEventListener('click', e => {
        const link = e.target.closest('a');
        if (link) {
            e.preventDefault();
            A.dialog('Ссылка из ответа', link.href, [], 'Копировать адрес')
                .then(result => { if (result) A.copy(link.href); });
        }
    }, true);
    Object.assign(A, { api, post, nextId, offline });
})();
