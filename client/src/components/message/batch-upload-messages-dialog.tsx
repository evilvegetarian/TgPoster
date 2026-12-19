import {useState} from "react";
import {Loader2, Upload} from "lucide-react";
import {useQueryClient} from "@tanstack/react-query";
import {toast} from "sonner";
import {Button} from "@/components/ui/button";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
    DialogTrigger
} from "@/components/ui/dialog";
import {MediaUploader} from "@/components/message/media-uploader";
import {usePostApiV1MessageBatchFromFiles} from "@/api/endpoints/message/message";

interface BatchUploadMessagesDialogProps {
    scheduleId: string;
    onSuccess?: () => void;
}

export function BatchUploadMessagesDialog({scheduleId, onSuccess}: BatchUploadMessagesDialogProps) {
    const queryClient = useQueryClient();
    const [open, setOpen] = useState(false);
    const [files, setFiles] = useState<File[]>([]);

    const {mutate: uploadBatch, isPending} = usePostApiV1MessageBatchFromFiles({
        mutation: {
            onSuccess: () => {
                toast.success("Файлы поставлены в очередь", {
                    description: `Создано постов: ${files.length}. Если настроены промпты и модель, подписи сгенерируются в фоне`
                });
                setFiles([]);
                setOpen(false);
                queryClient.invalidateQueries({queryKey: ["/api/v1/message"]});
                onSuccess?.();
            },
            onError: (error) => {
                toast.error("Ошибка загрузки", {
                    description: error.title || "Не удалось создать посты из файлов"
                });
            }
        }
    });

    const handleFilesAdded = (newFiles: File[]) => {
        setFiles((prev) => [...prev, ...newFiles]);
    };

    const handleFileRemove = (index: number) => {
        setFiles((prev) => prev.filter((_, i) => i !== index));
    };

    const handleSubmit = () => {
        if (files.length === 0) {
            toast.error("Добавьте хотя бы один файл");
            return;
        }
        uploadBatch({
            data: {
                ScheduleId: scheduleId,
                Files: files,
            }
        });
    };

    return (
        <Dialog open={open} onOpenChange={setOpen}>
            <DialogTrigger asChild>
                <Button variant="outline">
                    <Upload className="h-4 w-4 mr-2"/>
                    Загрузить пачкой
                </Button>
            </DialogTrigger>
            <DialogContent className="max-w-2xl sm:max-h-[85vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Массовая загрузка медиафайлов</DialogTitle>
                    <DialogDescription>
                        Каждый выбранный файл создаст отдельный пост в ближайшем свободном слоте расписания.
                        Если в расписании настроены модель OpenRouter и промпты, подписи будут сгенерированы автоматически в фоне
                    </DialogDescription>
                </DialogHeader>

                <div className="py-2">
                    <MediaUploader
                        files={files}
                        onFilesAdded={handleFilesAdded}
                        onFileRemove={handleFileRemove}
                        disabled={isPending}
                    />
                </div>

                <DialogFooter>
                    <Button type="button" variant="outline" onClick={() => setOpen(false)} disabled={isPending}>
                        Отмена
                    </Button>
                    <Button type="button" onClick={handleSubmit} disabled={isPending || files.length === 0}>
                        {isPending ? (
                            <>
                                <Loader2 className="mr-2 h-4 w-4 animate-spin"/>
                                Загрузка...
                            </>
                        ) : (
                            `Создать постов: ${files.length}`
                        )}
                    </Button>
                </DialogFooter>
            </DialogContent>
        </Dialog>
    );
}
