export function initialize(dotNetRef) {
    const handler = (e) => {
        if (e.key === 'Escape' && !e.defaultPrevented) {
            dotNetRef.invokeMethodAsync('CloseFromJs');
        }
    };
    document.addEventListener('keydown', handler);
    return { dispose: () => document.removeEventListener('keydown', handler) };
}
