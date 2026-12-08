import React from 'react';
import {
  FormProvider,
  useController,
  useForm,
  useFormContext,
  type ControllerRenderProps,
  type FieldErrors,
  type FieldPath,
  type FieldValues,
  type Resolver,
  type SubmitErrorHandler,
  type SubmitHandler,
  type UseFormProps,
  type UseFormReturn,
} from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import type { z } from 'zod';
import { Field, type FieldProps } from './Field';
import { toApiError, type ApiError } from '../../services/apiError';
import { cn } from '../../lib/utils';

// ─── Padrão de formulário: react-hook-form + zod (UX-015) ────────────────────
// - valida TODOS os campos no envio e mostra o erro junto de cada campo;
// - foca o primeiro campo inválido (e rola até ele);
// - resumo "N campos precisam de atenção" com role="alert" no topo;
// - depois da 1ª tentativa, revalida ao sair do campo.
//
// const schema = z.object({ descricao: z.string().trim().min(1, 'Descrição é obrigatória.') });
// const form = useZodForm(schema, { defaultValues: { descricao: '' } });
// <Form form={form} onSubmit={salvar}>
//   <FormErrorSummary />
//   <FormField name="descricao" label="Descrição" required>
//     {(field) => <Input {...field} />}
//   </FormField>
// </Form>

/** useForm já configurado com zod e com o comportamento de validação do DS. */
export function useZodForm<TSchema extends z.ZodType<FieldValues, FieldValues>>(
  schema: TSchema,
  options: Omit<UseFormProps<z.input<TSchema>, unknown, z.output<TSchema>>, 'resolver'> = {},
): UseFormReturn<z.input<TSchema>, unknown, z.output<TSchema>> {
  return useForm<z.input<TSchema>, unknown, z.output<TSchema>>({
    mode: 'onSubmit',
    reValidateMode: 'onBlur',
    shouldFocusError: true,
    ...options,
    resolver: zodResolver(schema as never) as unknown as Resolver<z.input<TSchema>, unknown, z.output<TSchema>>,
  });
}

export interface FormProps<TValues extends FieldValues, TTransformed = TValues>
  extends Omit<React.FormHTMLAttributes<HTMLFormElement>, 'onSubmit' | 'onInvalid'> {
  form: UseFormReturn<TValues, unknown, TTransformed>;
  onSubmit: SubmitHandler<TTransformed>;
  onInvalid?: SubmitErrorHandler<TValues>;
  children: React.ReactNode;
}

/** <form noValidate> ligado ao react-hook-form (sem balões nativos do navegador). */
export function Form<TValues extends FieldValues, TTransformed = TValues>({
  form,
  onSubmit,
  onInvalid,
  children,
  className,
  ...props
}: FormProps<TValues, TTransformed>) {
  return (
    <FormProvider {...form}>
      <form noValidate className={className} onSubmit={form.handleSubmit(onSubmit, onInvalid)} {...props}>
        {children}
      </form>
    </FormProvider>
  );
}

export interface FormFieldProps<TValues extends FieldValues, TName extends FieldPath<TValues>>
  extends Omit<FieldProps, 'children' | 'error'> {
  name: TName;
  children: (field: ControllerRenderProps<TValues, TName>) => React.ReactNode;
}

/**
 * Campo ligado ao formulário: mostra o erro do zod sob o controle e repassa
 * value/onChange/onBlur/ref. O controle (Input, Select, SearchableSelect…)
 * recebe id e aria-* do Field automaticamente.
 */
export function FormField<TValues extends FieldValues, TName extends FieldPath<TValues>>({
  name,
  children,
  ...fieldProps
}: FormFieldProps<TValues, TName>) {
  const { control } = useFormContext<TValues>();
  const { field, fieldState } = useController<TValues, TName>({ name, control });
  return (
    <Field {...fieldProps} error={fieldState.error?.message}>
      {children(field)}
    </Field>
  );
}

type FlatError = { name: string; message: string };

function flattenErrors(errors: FieldErrors, prefix = ''): FlatError[] {
  const out: FlatError[] = [];
  for (const [key, value] of Object.entries(errors)) {
    if (!value || key === 'root') continue;
    const name = prefix ? `${prefix}.${key}` : key;
    const v = value as { message?: unknown; type?: unknown };
    if (typeof v.message === 'string' && v.message) out.push({ name, message: v.message });
    else if (typeof value === 'object') out.push(...flattenErrors(value as FieldErrors, name));
  }
  return out;
}

/**
 * Resumo de erros (role="alert") exibido depois de uma tentativa de envio.
 * Cada item foca o campo correspondente.
 */
export function FormErrorSummary({ className }: { className?: string }) {
  const { formState, setFocus } = useFormContext();
  const items = flattenErrors(formState.errors);
  if (formState.submitCount === 0 || items.length === 0) return null;
  return (
    <div role="alert" className={cn('rounded-lg border border-danger-border bg-danger-bg px-3 py-2.5 text-sm text-danger-fg', className)}>
      <p className="font-semibold">
        {items.length === 1 ? '1 campo precisa de atenção' : `${items.length} campos precisam de atenção`}
      </p>
      <ul className="mt-1 list-disc space-y-0.5 pl-5">
        {items.map(item => (
          <li key={item.name}>
            <button
              type="button"
              className="text-left underline underline-offset-2 hover:no-underline"
              onClick={() => setFocus(item.name)}
            >
              {item.message}
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

function hasPath(obj: unknown, path: string): boolean {
  let cur: unknown = obj;
  for (const key of path.split('.')) {
    if (cur === null || typeof cur !== 'object' || !(key in (cur as Record<string, unknown>))) return false;
    cur = (cur as Record<string, unknown>)[key];
  }
  return true;
}

/**
 * Recusa da API no formulário: cada erro de campo vai para o campo (e entra no
 * resumo "N campos precisam de atenção"), com foco no primeiro; o que não tiver
 * campo no formulário vira o erro geral (`FormRootError`). Devolve o ApiError
 * para a tela decidir o resto (ex.: conflito de edição → "Recarregar").
 *
 *   } catch (err) { applyApiErrors(form, err, 'Não foi possível salvar o cliente.'); }
 */
export function applyApiErrors<TValues extends FieldValues>(
  form: UseFormReturn<TValues, any, any>,
  err: unknown,
  fallback: string,
  options: { fieldMap?: Record<string, string> } = {},
): ApiError {
  const apiError = toApiError(err, fallback);
  const values = form.getValues();
  const leftovers: string[] = [];
  let first: FieldPath<TValues> | null = null;
  for (const [apiField, message] of Object.entries(apiError.fieldErrors)) {
    const name = (options.fieldMap?.[apiField] ?? apiField) as FieldPath<TValues>;
    if (hasPath(values, name)) {
      form.setError(name, { type: 'server', message });
      first ??= name;
    } else {
      leftovers.push(message);
    }
  }
  if (first) {
    const target = first;
    // Depois do re-render: o campo pode estar numa seção que acabou de abrir.
    setTimeout(() => {
      try { form.setFocus(target); } catch { /* campo sem ref focável */ }
    }, 0);
  }
  if (!first || leftovers.length > 0) {
    form.setError('root', { type: 'server', message: leftovers.length > 0 ? leftovers.join(' ') : apiError.message });
  }
  return apiError;
}

/** Erro geral do formulário (ex.: erro da API) via `form.setError('root', { message })`. */
export function FormRootError({ className }: { className?: string }) {
  const { formState } = useFormContext();
  const message = formState.errors.root?.message;
  if (!message) return null;
  return (
    <div role="alert" className={cn('rounded-lg border border-danger-border bg-danger-bg px-3 py-2.5 text-sm text-danger-fg', className)}>
      {message}
    </div>
  );
}
