import React, {useState} from "react"
import {Edit, Upload, X, Sparkles, Loader2} from "lucide-react" // Добавил иконки для красоты
import {Button} from "@/components/ui/button"
import {Dialog, DialogContent, DialogHeader, DialogTitle, DialogTrigger, DialogFooter} from "@/components/ui/dialog"
import {Input} from "@/components/ui/input"
import {Label} from "@/components/ui/label"
import {FilePreview} from "./file-preview"
import type {MessageResponse} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {usePostApiV1MessageAiContent, usePutApiV1MessageId} from "@/api/endpoints/message/message.ts";
import {toast} from "sonner";
import {z} from "zod";
import {Controller, useForm} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {Form, FormControl, FormField, FormItem, FormLabel, FormMessage} from "@/components/ui/form.tsx";
import {localDateTimeToUtcIso, utcToLocalString} from "@/utils/convertLocalToIsoTime.tsx";
import {Textarea} from "@/components/ui/textarea.tsx";
import {TimeSuggestions} from "@/components/message/time-suggestions.tsx";
import {CrossPostToggle} from "@/components/cross-post/cross-post-toggle.tsx";

const formSchema = z.object({
    scheduleId: z.string().min(1, "Необходимо расписание"),
    timePosting: z.string({required_error: "Выберите дату"}),
    textMessage: z.string().max(4096).nullable().optional(),
    translatedText: z.string(),
    oldFiles: z.array(z.string()),
    newFiles: z.array(z.instanceof(File)),
    crossPostEnabled: z.boolean(),
    crossPostFormat: z.enum(["Inherit", "Teaser", "Full", "Announcement"])
});

type EditMessageFormValues = z.infer<typeof formSchema>;

interface EditMessageDialogProps {
    message: MessageResponse,
    availableTimes?: string[] | null,
    onTimeSelect: (time: string) => void;
    onSuccess?: () => void;
    timeZone?: string | null;
}

export function EditMessageDialog({message, availableTimes, onTimeSelect, onSuccess, timeZone}: EditMessageDialogProps) {
    const [open, setOpen] = useState(false); // 1. Контролируемый диалог
    const [aiTopic, setAiTopic] = useState("");
    const textReadOnly = message.isSent && !message.canEditPublishedText;
    const savedTranslation = message.isSent && message.translationStatus !== "Ready" ? "" : message.translatedText ?? "";
    const languageName = message.translationLanguage
        ? new Intl.DisplayNames("ru", {type: "language"}).of(message.translationLanguage)
        : undefined;

    const form = useForm<EditMessageFormValues>({
        resolver: zodResolver(formSchema),
        resetOptions: {keepDirtyValues: true},
        values: {
            textMessage: message?.textMessage ?? "",
            translatedText: savedTranslation,
            timePosting: utcToLocalString(message?.timePosting, timeZone),
            scheduleId: message?.scheduleId,
            oldFiles: message.files?.map(x => x.id) ?? [],
            newFiles: [],
            crossPostEnabled: message.crossPostEnabled ?? true,
            crossPostFormat: message.crossPostFormat ?? "Inherit"
        }
    });

    const {
        mutate: aiContentMutate,
        isPending: aiContentIsPending
    } = usePostApiV1MessageAiContent({
        mutation: {
            onSuccess: (data) => {
                if (data?.content) {
                    form.setValue('textMessage', data.content, {shouldValidate: true, shouldDirty: true});
                    toast.success("Текст сгенерирован");
                } else {
                    toast.warning("AI не вернул контент");
                }
            },
            onError: (err) => {
                toast.error("Ошибка генерации", {description: err.title ?? "Не удалось сгенерировать текст"});
            },
        },
    });

    const {mutate: updateMutate, isPending: updateIsPending} = usePutApiV1MessageId({
        mutation: {
            onSuccess: () => {
                toast.success("Сохранено", {description: "Сообщение успешно обновлено"});
                setOpen(false);
                setAiTopic("");
                form.reset();
                onSuccess?.();
            },
            onError: (err) => {
                toast.error("Ошибка", {description: err.title ?? "Не удалось обновить сообщение"});
            },
        },
    });

    const watchedOldFiles = form.watch('oldFiles');
    const watchedNewFiles = form.watch('newFiles');

    const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
        if (e.target.files?.length) {
            const currentFiles = form.getValues('newFiles');
            form.setValue('newFiles', [...currentFiles, ...Array.from(e.target.files)]);
        }
    };

    const removeNewFile = (index: number) => {
        const currentFiles = form.getValues('newFiles');
        form.setValue('newFiles', currentFiles.filter((_, i) => i !== index));
    };

    const removeOldFile = (fileId: string) => {
        const currentFiles = form.getValues('oldFiles');
        form.setValue('oldFiles', currentFiles.filter((id) => id !== fileId));
    };

    const handleTimeSuggestionClick = (time: string) => {
        form.setValue('timePosting', utcToLocalString(time, timeZone), {shouldValidate: true, shouldDirty: true});
        onTimeSelect(time);
    };

    const handleAIContent = () => {
        const currentText = form.getValues('textMessage')?.trim();
        aiContentMutate({
            data: {
                ScheduleId: form.getValues('scheduleId'),
                MessageId: message.id,
                TextMessage: currentText || undefined,
                Topic: aiTopic.trim() || undefined,
                ExistingFileIds: watchedOldFiles.length > 0 ? watchedOldFiles : undefined,
                Files: watchedNewFiles.length > 0 ? watchedNewFiles : undefined,
            },
        });
    };

    const currentTextValue = form.watch('textMessage')?.trim() ?? "";
    const originalChanged = form.formState.dirtyFields.textMessage;
    const translationChanged = form.formState.dirtyFields.translatedText;

    const onSubmit = (values: EditMessageFormValues) => {
        updateMutate({
            id: message.id,
            data: {
                ScheduleId: values.scheduleId,
                TimePosting: localDateTimeToUtcIso(values.timePosting, timeZone),
                TextMessage: values.textMessage || undefined,
                TranslatedText: currentTextValue && message.translationLanguage && translationChanged
                    ? values.translatedText.trim() : undefined,
                OldFiles: values.oldFiles,
                NewFiles: values.newFiles,
                CrossPostEnabled: values.crossPostEnabled,
                CrossPostFormat: values.crossPostFormat
            }
        });
    };

    return (
        <Dialog open={open} onOpenChange={setOpen}>
            <DialogTrigger asChild>
                <Button variant="ghost" size="sm">
                    <Edit className="h-4 w-4 mr-1"/>
                    Редактировать
                </Button>
            </DialogTrigger>
            <DialogContent className="max-w-2xl sm:max-h-[85vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Редактирование сообщения</DialogTitle>
                </DialogHeader>

                <Form {...form}>
                    <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-6 py-2">
                        {message.isSent && (
                            <p className="rounded-md border bg-muted/50 p-3 text-sm text-muted-foreground">
                                Пост уже опубликован: изменится текст в канале. Репосты и кросс-посты не обновятся
                            </p>
                        )}
                        <div className="space-y-2">
                            {!textReadOnly && (
                                <div className="flex flex-col sm:flex-row gap-2">
                                    <Input
                                        placeholder="Тема поста или подсказка для AI (необязательно)"
                                        value={aiTopic}
                                        onChange={(e) => setAiTopic(e.target.value)}
                                        disabled={aiContentIsPending}
                                    />
                                    <Button
                                        variant="outline"
                                        type="button"
                                        className="gap-1.5 shrink-0 border-violet-200 hover:bg-violet-50 text-violet-700"
                                        onClick={handleAIContent}
                                        disabled={aiContentIsPending}
                                    >
                                        {aiContentIsPending ? <Loader2 className="h-4 w-4 animate-spin"/> :
                                            <Sparkles className="h-4 w-4"/>}
                                        {aiContentIsPending
                                            ? "Генерация..."
                                            : currentTextValue
                                                ? "AI: переписать"
                                                : "AI: сгенерировать"}
                                    </Button>
                                </div>
                            )}
                            <FormField
                                control={form.control}
                                name="textMessage"
                                render={({field}) => (
                                    <FormItem>
                                        <FormLabel>Сообщение</FormLabel>
                                        <FormControl>
                                            <Textarea
                                                placeholder="Введите текст поста..."
                                                className="min-h-[120px] resize-y"
                                                readOnly={textReadOnly}
                                                {...field}
                                                value={field.value?.toString() ?? ''}
                                            />
                                        </FormControl>
                                        {textReadOnly && (
                                            <p className="text-sm text-muted-foreground">
                                                Пост опубликован до обновления — текст можно изменить только в Telegram
                                            </p>
                                        )}
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />
                        </div>

                        {languageName && currentTextValue && (
                            <FormField
                                control={form.control}
                                name="translatedText"
                                render={({field}) => (
                                    <FormItem>
                                        <FormLabel>Перевод на {languageName.toLowerCase()}</FormLabel>
                                        <FormControl>
                                            <Textarea className="min-h-[100px] resize-y" {...field}
                                                      placeholder={message.translationStatus === "Pending"
                                                          ? "Перевод готовится…" : "Введите перевод"}
                                                      readOnly={textReadOnly}/>
                                        </FormControl>
                                        <p className="text-sm text-muted-foreground">
                                            {message.isSent
                                                ? "После публикации оба текста редактируются вручную."
                                                : originalChanged && !translationChanged
                                                    ? "После сохранения перевод обновится автоматически."
                                                    : "Можно исправить перевод вручную или очистить поле, чтобы убрать его."}
                                        </p>
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />
                        )}

                        <Controller
                            control={form.control}
                            name="crossPostEnabled"
                            render={({field}) => (
                                <CrossPostToggle
                                    id="edit-cross-post"
                                    enabled={field.value}
                                    onEnabledChange={field.onChange}
                                    format={form.watch("crossPostFormat")}
                                    onFormatChange={(value) => form.setValue("crossPostFormat", value, {shouldDirty: true})}
                                    disabled={updateIsPending}
                                />
                            )}
                        />

                        {!message.isSent && <div className="space-y-3">
                            <FormField
                                control={form.control}
                                name="timePosting"
                                render={({field}) => (
                                    <FormItem className="flex flex-col">
                                        <FormLabel>Время публикации</FormLabel>
                                        <FormControl>
                                            <Input
                                                type="datetime-local"
                                                {...field}
                                                className="w-[240px]"
                                            />
                                        </FormControl>
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />

                            <TimeSuggestions
                                availableTimes={availableTimes}
                                onSelect={handleTimeSuggestionClick}
                                timeZone={timeZone}
                            />
                        </div>}

                        <div className="space-y-3">
                            <Label>Медиафайлы</Label>

                            <div className="grid grid-cols-2 sm:grid-cols-4 gap-4">
                                {message.files?.filter(f => watchedOldFiles.includes(f.id)).map((file) => (
                                    <FilePreview
                                        key={file.id}
                                        file={file}
                                        showRemoveButton={!message.isSent}
                                        onRemove={() => removeOldFile(file.id)}
                                    />
                                ))}

                                {!message.isSent && watchedNewFiles.map((file, index) => (
                                    <div key={`new-${index}`} className="relative group aspect-square">
                                        <div
                                            className="w-full h-full bg-muted rounded-lg border flex flex-col items-center justify-center overflow-hidden p-2 text-center">
                                            {file.type.startsWith('image/') ? (
                                                <img
                                                    src={URL.createObjectURL(file)}
                                                    alt="preview"
                                                    className="w-full h-full object-cover"
                                                    onLoad={(e) => URL.revokeObjectURL(e.currentTarget.src)} // Память!
                                                />
                                            ) : (
                                                <span
                                                    className="text-xs text-muted-foreground break-all line-clamp-3">{file.name}</span>
                                            )}
                                        </div>
                                        <Button
                                            type="button"
                                            variant="destructive"
                                            size="icon"
                                            className="absolute -top-2 -right-2 h-6 w-6 rounded-full shadow-md opacity-0 group-hover:opacity-100 transition-opacity"
                                            onClick={() => removeNewFile(index)}
                                        >
                                            <X className="h-3 w-3"/>
                                        </Button>
                                    </div>
                                ))}

                                {!message.isSent && <label
                                    className="cursor-pointer aspect-square border-2 border-dashed border-muted-foreground/25 rounded-lg flex flex-col items-center justify-center hover:border-primary/50 hover:bg-muted/50 transition-all">
                                    <Upload className="h-6 w-6 mb-2 text-muted-foreground"/>
                                    <span className="text-xs text-muted-foreground">Добавить</span>
                                    <Input
                                        type="file"
                                        multiple
                                        accept="image/*,video/*"
                                        onChange={handleFileChange}
                                        className="hidden"
                                        onClick={(e) => (e.currentTarget.value = "")}
                                    />
                                </label>}
                            </div>
                        </div>

                        <DialogFooter>
                            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
                                Отмена
                            </Button>
                            <Button type="submit" disabled={updateIsPending}>
                                {updateIsPending && <Loader2 className="mr-2 h-4 w-4 animate-spin"/>}
                                Сохранить изменения
                            </Button>
                        </DialogFooter>
                    </form>
                </Form>
            </DialogContent>
        </Dialog>
    )
}